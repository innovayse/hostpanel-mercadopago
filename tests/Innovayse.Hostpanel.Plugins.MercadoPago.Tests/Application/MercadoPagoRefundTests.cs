using System.Net;
using System.Text.Json;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.MercadoPago.Domain.Enums;
using Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure.Exceptions;
using Innovayse.Hostpanel.Plugins.MercadoPago.Tests.Support;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Tests.Application;

/// <summary>
/// Refunds: the idempotency key, the retry of a refund that already happened, and every refusal before money moves.
/// </summary>
public sealed class MercadoPagoRefundTests
{
    /// <summary>The header that carries the idempotency key.</summary>
    private const string KeyHeader = "X-Idempotency-Key";

    /// <summary>The key of refund <c>refund-1</c> of the sample payment for 400 minor units.</summary>
    private const string FirstKey = "r9H1HSvmr_OEY0Yvwssah4N4XL5c9bIBDU1UpxkUIsw";

    /// <summary>A refund of 4.00 with nothing refunded before it.</summary>
    private static readonly RefundInstruction First =
        new(MercadoPagoSamples.OrderReference, 400, "refund-1", AlreadyRefundedMinor: 0);

    /// <summary>
    /// Builds a harness whose payment search answers with the given payments and whose refund endpoint accepts a
    /// refund.
    /// </summary>
    /// <param name="payments">The payments, as JSON objects; the paid sample payment when none is given.</param>
    /// <returns>The harness.</returns>
    private static GatewayHarness HarnessWith(params string[] payments)
    {
        var harness = HarnessWithoutRefundEndpoint(payments);
        harness.Handler.Reply(
            HttpMethod.Post, MercadoPagoSamples.RefundsPath, HttpStatusCode.Created, MercadoPagoSamples.Refund());
        return harness;
    }

    /// <summary>Reads the idempotency key of every refund the gateway sent, in order.</summary>
    /// <param name="harness">The harness the gateway ran in.</param>
    /// <returns>The keys.</returns>
    private static List<string> SentKeys(GatewayHarness harness)
    {
        return harness.Handler.Requests
            .Where(r => r.Method == HttpMethod.Post)
            .Select(r => r.Headers[KeyHeader])
            .ToList();
    }

    /// <summary>Builds a harness with no refund endpoint, so a refund that is sent fails the test loudly.</summary>
    /// <param name="payments">The payments, as JSON objects; the paid sample payment when none is given.</param>
    /// <returns>The harness.</returns>
    private static GatewayHarness HarnessWithoutRefundEndpoint(params string[] payments)
    {
        var harness = new GatewayHarness();
        string[] found = payments.Length == 0 ? [MercadoPagoSamples.Payment()] : payments;
        harness.Handler.Reply(
            HttpMethod.Get, MercadoPagoSamples.SearchPath, HttpStatusCode.OK, MercadoPagoSamples.Search(found));
        return harness;
    }

    /// <summary>
    /// A refund reads the payment, then refunds the exact amount under a key made from the refund id, and answers the
    /// refund id.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_RefundsTheExactAmountUnderTheKeyOfTheRefundId()
    {
        var harness = HarnessWith();

        var reference = await harness.Gateway.RefundAsync(First, CancellationToken.None);

        Assert.Equal(MercadoPagoSamples.RefundId, reference);
        Assert.Equal(HttpMethod.Get, harness.Handler.Requests[0].Method);
        var sent = harness.Handler.Requests[1];
        Assert.Equal(HttpMethod.Post, sent.Method);
        Assert.Equal(MercadoPagoSamples.RefundsPath, sent.Path);
        Assert.Equal(FirstKey, sent.Headers[KeyHeader]);
        Assert.Equal("Bearer " + GatewayHarness.TestToken, sent.Headers["Authorization"]);
        using var body = JsonDocument.Parse(sent.Body);
        Assert.Equal(4.00m, body.RootElement.GetProperty("amount").GetDecimal());
    }

    /// <summary>A retry of the same refund carries the same key, and another refund carries another key.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_RetriedWithTheSameRefundId_SendsTheSameKey()
    {
        var harness = HarnessWith();

        await harness.Gateway.RefundAsync(First, CancellationToken.None);
        await harness.Gateway.RefundAsync(First, CancellationToken.None);
        await harness.Gateway.RefundAsync(First with { RefundId = "refund-2" }, CancellationToken.None);

        var keys = SentKeys(harness);
        Assert.Equal(3, keys.Count);
        Assert.Equal(keys[0], keys[1]);
        Assert.NotEqual(keys[0], keys[2]);
    }

    /// <summary>
    /// The overload without a refund id always sends, under a new key each time, and does not look at the refunded
    /// total.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_WithoutARefundId_SendsUnderANewKeyEachTime()
    {
        var harness = HarnessWith(MercadoPagoSamples.Payment(refunded: "null"));

        await harness.Gateway.RefundAsync(MercadoPagoSamples.OrderReference, 400, CancellationToken.None);
        await harness.Gateway.RefundAsync(MercadoPagoSamples.OrderReference, 400, CancellationToken.None);

        var keys = SentKeys(harness);
        Assert.Equal(2, keys.Count);
        Assert.NotEqual(keys[0], keys[1]);
    }

    /// <summary>A refund that is being processed is accepted as well as an approved one.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_AcceptsARefundThatIsBeingProcessed()
    {
        var harness = HarnessWithoutRefundEndpoint();
        harness.Handler.Reply(
            HttpMethod.Post,
            MercadoPagoSamples.RefundsPath,
            HttpStatusCode.Created,
            MercadoPagoSamples.Refund("in_process"));

        var reference = await harness.Gateway.RefundAsync(First, CancellationToken.None);

        Assert.Equal(MercadoPagoSamples.RefundId, reference);
    }

    /// <summary>
    /// A refund that was rejected, cancelled or is in an unknown state is raised and never reported as done, with one
    /// warning and no secret.
    /// </summary>
    /// <param name="status">The refund status word.</param>
    /// <param name="name">The name the warning shows for it.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("rejected", "Rejected")]
    [InlineData("cancelled", "Cancelled")]
    [InlineData("something_new", "Unknown")]
    public async Task RefundAsync_RaisesWhenTheRefundDidNotHappen(string status, string name)
    {
        var harness = HarnessWithoutRefundEndpoint();
        harness.Handler.Reply(
            HttpMethod.Post, MercadoPagoSamples.RefundsPath, HttpStatusCode.Created, MercadoPagoSamples.Refund(status));

        var ex = await Assert.ThrowsAsync<MercadoPagoApiException>(
            () => harness.Gateway.RefundAsync(First, CancellationToken.None));

        Assert.Equal(MercadoPagoFailureKind.RefundNotDone, ex.Kind);
        var warning = Assert.Single(harness.Logger.Entries);
        Assert.Equal(LogLevel.Warning, warning.Level);
        Assert.Contains(name, warning.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(GatewayHarness.TestToken, warning.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// An answer without a refund id is raised, because there is nothing to hand the host as the reference.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_RaisesAnAnswerWithoutARefundId()
    {
        var harness = HarnessWithoutRefundEndpoint();
        harness.Handler.Reply(
            HttpMethod.Post,
            MercadoPagoSamples.RefundsPath,
            HttpStatusCode.Created,
            "{\"id\":null,\"status\":\"approved\"}");

        var ex = await Assert.ThrowsAsync<MercadoPagoApiException>(
            () => harness.Gateway.RefundAsync(First, CancellationToken.None));

        Assert.Equal(MercadoPagoFailureKind.RefundNotDone, ex.Kind);
    }

    /// <summary>
    /// When the refunded total already covers the amount, the refund happened earlier: nothing is sent and the payment
    /// id answers.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_WhenTheRefundedTotalCoversIt_SendsNothingAndAnswersThePaymentId()
    {
        var harness = HarnessWithoutRefundEndpoint(MercadoPagoSamples.Payment(refunded: "4.00"));

        var reference = await harness.Gateway.RefundAsync(First, CancellationToken.None);

        Assert.Equal(MercadoPagoSamples.PaymentId, reference);
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Post, MercadoPagoSamples.RefundsPath));
        var note = Assert.Single(harness.Logger.Entries);
        Assert.Equal(LogLevel.Information, note.Level);
        Assert.Contains("refund-1", note.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// A payment refunded in full is still found, so a retry of its refund is answered without a call.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_ForAFullyRefundedPayment_AnswersTheRetryWithoutACall()
    {
        var harness = HarnessWithoutRefundEndpoint(MercadoPagoSamples.Payment("refunded", refunded: "10.50"));

        var reference = await harness.Gateway.RefundAsync(First with { AmountMinor = 1050 }, CancellationToken.None);

        Assert.Equal(MercadoPagoSamples.PaymentId, reference);
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Post, MercadoPagoSamples.RefundsPath));
    }

    /// <summary>
    /// What the host had already recorded is subtracted: a second refund of the same amount is a new refund and is
    /// sent.
    /// </summary>
    /// <param name="refunded">The refunded total Mercado Pago reports.</param>
    /// <param name="alreadyRefundedMinor">What the host recorded before this refund.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("4.00", 400L)]
    [InlineData("2.00", 0L)]
    [InlineData("0", 0L)]
    public async Task RefundAsync_WhenTheTotalDoesNotCoverIt_SendsTheRefund(string refunded, long alreadyRefundedMinor)
    {
        var harness = HarnessWith(MercadoPagoSamples.Payment(refunded: refunded));

        var reference = await harness.Gateway.RefundAsync(
            First with { AlreadyRefundedMinor = alreadyRefundedMinor }, CancellationToken.None);

        Assert.Equal(MercadoPagoSamples.RefundId, reference);
        Assert.Equal(1, harness.Handler.Count(HttpMethod.Post, MercadoPagoSamples.RefundsPath));
    }

    /// <summary>
    /// A refunded total that is missing, not a number, not exact or negative throws and sends nothing.
    /// </summary>
    /// <param name="refunded">The refunded total as the JSON value.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("null")]
    [InlineData("\"4.00\"")]
    [InlineData("4.005")]
    [InlineData("-1")]
    public async Task RefundAsync_WithAnUnreadableRefundedTotal_ThrowsAndSendsNothing(string refunded)
    {
        var harness = HarnessWithoutRefundEndpoint(MercadoPagoSamples.Payment(refunded: refunded));

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => harness.Gateway.RefundAsync(First, CancellationToken.None));

        Assert.Equal(0, harness.Handler.Count(HttpMethod.Post, MercadoPagoSamples.RefundsPath));
    }

    /// <summary>An order that is not proven paid has nothing to refund, and nothing is sent.</summary>
    /// <param name="payment">The payment, as a JSON object.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("{\"id\":1,\"status\":\"pending\",\"external_reference\":\"INV-1001\",\"currency_id\":\"ARS\"}")]
    [InlineData("{\"id\":1,\"status\":\"approved\",\"external_reference\":\"INV-9999\",\"currency_id\":\"ARS\"}")]
    public async Task RefundAsync_RefusesAnOrderThatIsNotProvenPaid(string payment)
    {
        var harness = HarnessWithoutRefundEndpoint(payment);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => harness.Gateway.RefundAsync(First, CancellationToken.None));

        Assert.Equal(0, harness.Handler.Count(HttpMethod.Post, MercadoPagoSamples.RefundsPath));
    }

    /// <summary>
    /// An order with no payment, with two payments that took money, or paid in the other mode is not refunded.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_RefusesAnAmbiguousOrForeignPayment()
    {
        var none = new GatewayHarness();
        none.Handler.Reply(
            HttpMethod.Get, MercadoPagoSamples.SearchPath, HttpStatusCode.OK, MercadoPagoSamples.Search());
        var two = HarnessWithoutRefundEndpoint(MercadoPagoSamples.Payment(), MercadoPagoSamples.Payment(id: "1"));
        var live = HarnessWithoutRefundEndpoint(MercadoPagoSamples.Payment(liveMode: "true"));

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => none.Gateway.RefundAsync(First, CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => two.Gateway.RefundAsync(First, CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => live.Gateway.RefundAsync(First, CancellationToken.None));
    }

    /// <summary>
    /// An amount that is not positive, a negative recorded total and a blank refund id are refused before Mercado Pago
    /// is called.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_RefusesBadInputBeforeAnyCall()
    {
        var harness = new GatewayHarness();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => harness.Gateway.RefundAsync(First with { AmountMinor = 0 }, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => harness.Gateway.RefundAsync(First with { AlreadyRefundedMinor = -1 }, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => harness.Gateway.RefundAsync(MercadoPagoSamples.OrderReference, 0, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(
            () => harness.Gateway.RefundAsync(First with { GatewayOrderId = " " }, CancellationToken.None));

        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>
    /// A refund instruction with an empty or white space refund id is refused before any call, because the id is what
    /// makes a retry safe.
    /// </summary>
    /// <param name="refundId">The refund id.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public async Task RefundAsync_RefusesAnEmptyRefundId(string refundId)
    {
        var harness = new GatewayHarness();

        await Assert.ThrowsAsync<ArgumentException>(
            () => harness.Gateway.RefundAsync(First with { RefundId = refundId }, CancellationToken.None));

        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>
    /// A refusal by Mercado Pago is raised with its status and code, and neither the token nor its message appears in
    /// it.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_RaisesARefusal_WithoutLeakingTheTokenOrTheBody()
    {
        var harness = HarnessWithoutRefundEndpoint();
        harness.Handler.Reply(
            HttpMethod.Post,
            MercadoPagoSamples.RefundsPath,
            HttpStatusCode.BadRequest,
            MercadoPagoSamples.Error(),
            "req-7");

        var ex = await Assert.ThrowsAsync<MercadoPagoApiException>(
            () => harness.Gateway.RefundAsync(First, CancellationToken.None));

        Assert.Equal(MercadoPagoFailureKind.Refused, ex.Kind);
        Assert.Equal(HttpStatusCode.BadRequest, ex.HttpStatus);
        Assert.Equal("bad_request", ex.ErrorCode);
        Assert.Equal("req-7", ex.RequestId);
        Assert.DoesNotContain(GatewayHarness.TestToken, ex.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("secret detail", ex.ToString(), StringComparison.Ordinal);
    }

    /// <summary>A currency with no decimals is refunded as a whole number.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_InACurrencyWithoutDecimals_SendsAWholeAmount()
    {
        var harness = new GatewayHarness(new Dictionary<string, string?> { [MercadoPagoConfigKeys.Currency] = "CLP" });
        harness.Handler.Reply(
            HttpMethod.Get,
            MercadoPagoSamples.SearchPath,
            HttpStatusCode.OK,
            MercadoPagoSamples.Search(MercadoPagoSamples.Payment(currency: "CLP", amount: "1050")));
        harness.Handler.Reply(
            HttpMethod.Post, MercadoPagoSamples.RefundsPath, HttpStatusCode.Created, MercadoPagoSamples.Refund());

        await harness.Gateway.RefundAsync(First with { AmountMinor = 1050 }, CancellationToken.None);

        using var body = JsonDocument.Parse(harness.Handler.Requests.Single(r => r.Method == HttpMethod.Post).Body);
        Assert.Equal(1050m, body.RootElement.GetProperty("amount").GetDecimal());
    }
}
