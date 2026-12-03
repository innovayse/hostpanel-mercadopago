using System.Net;
using System.Text.Json;
using Hostpanel.Sdk.Plugins.Enums;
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
    /// <summary>The key of refund <c>refund-1</c> of the sample payment for 400 minor units.</summary>
    private const string FirstKey = "r9H1HSvmr_OEY0Yvwssah4N4XL5c9bIBDU1UpxkUIsw";

    /// <summary>The id of an earlier refund of the sample payment, which a retry must answer.</summary>
    private const string EarlierRefundId = "555000111";

    /// <summary>A refund of 4.00 with nothing refunded before it.</summary>
    private static readonly RefundInstruction First =
        new(MercadoPagoSamples.OrderReference, 400, "refund-1", AlreadyRefundedMinor: 0);

    /// <summary>
    /// Builds a harness whose search answers with the given payments and whose refund endpoint accepts a refund.
    /// </summary>
    /// <param name="payments">The payments, as JSON objects; the paid sample payment when none is given.</param>
    /// <returns>The harness.</returns>
    private static GatewayHarness HarnessWith(params string[] payments)
    {
        return HarnessWithoutRefundEndpoint(payments).RefundCreated();
    }

    /// <summary>Builds a harness with no refund endpoint, so a refund that is sent fails the test loudly.</summary>
    /// <param name="payments">The payments, as JSON objects; the paid sample payment when none is given.</param>
    /// <returns>The harness.</returns>
    private static GatewayHarness HarnessWithoutRefundEndpoint(params string[] payments)
    {
        string[] found = payments.Length == 0 ? [MercadoPagoSamples.Payment()] : payments;
        return new GatewayHarness().Payments(found);
    }

    /// <summary>Reads the idempotency key of every refund the gateway sent, in order.</summary>
    /// <param name="harness">The harness the gateway ran in.</param>
    /// <returns>The keys.</returns>
    private static List<string> SentKeys(GatewayHarness harness)
    {
        return harness.Handler.Requests
            .Where(r => r.Method == HttpMethod.Post)
            .Select(r => r.Headers[MercadoPagoSamples.IdempotencyHeader])
            .ToList();
    }

    /// <summary>
    /// A refund reads the payment, then refunds the exact amount under a key made from the refund id, and answers with
    /// the id of the refund Mercado Pago made.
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
        Assert.Equal(FirstKey, sent.Headers[MercadoPagoSamples.IdempotencyHeader]);
        Assert.Equal(GatewayHarness.TestAuthorization, sent.Headers["Authorization"]);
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
    /// A retry after a connection broke on the refund call carries the same key, so Mercado Pago returns the first
    /// refund instead of making a second one.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_RetriedAfterATransportFailure_SendsTheSameKey()
    {
        var harness = HarnessWithoutRefundEndpoint();
        harness.Handler.Fail(
            HttpMethod.Post,
            MercadoPagoSamples.RefundsPath,
            new HttpRequestException("secret detail"));
        harness.RefundCreated();

        var failure = await Assert.ThrowsAsync<MercadoPagoApiException>(
            () => harness.Gateway.RefundAsync(First, CancellationToken.None));
        var reference = await harness.Gateway.RefundAsync(First, CancellationToken.None);

        Assert.Equal(MercadoPagoFailureKind.Transport, failure.Kind);
        Assert.Equal(MercadoPagoSamples.RefundId, reference);
        var keys = SentKeys(harness);
        Assert.Equal(2, keys.Count);
        Assert.Equal(keys[0], keys[1]);
        Assert.Equal(FirstKey, keys[0]);
    }

    /// <summary>A timeout on the refund call is a transport failure that is raised and logged, not a refund.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_RaisesATimeoutOnTheRefundCall()
    {
        var harness = HarnessWithoutRefundEndpoint();
        harness.Handler.Fail(HttpMethod.Post, MercadoPagoSamples.RefundsPath, new TaskCanceledException());

        var ex = await Assert.ThrowsAsync<MercadoPagoApiException>(
            () => harness.Gateway.RefundAsync(First, CancellationToken.None));

        Assert.Equal(MercadoPagoFailureKind.Transport, ex.Kind);
        Assert.Contains(
            "create refund timed out",
            harness.Logger.SingleMessage(LogLevel.Warning),
            StringComparison.Ordinal);
    }

    /// <summary>A refund that is being processed is accepted as well as an approved one.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_AcceptsARefundThatIsBeingProcessed()
    {
        var harness = HarnessWithoutRefundEndpoint().RefundCreated("in_process");

        var reference = await harness.Gateway.RefundAsync(First, CancellationToken.None);

        Assert.Equal(MercadoPagoSamples.RefundId, reference);
    }

    /// <summary>
    /// A refund that was rejected, cancelled or is in an unknown state is raised and never reported as done, with one
    /// warning that names the payment and the state and no secret.
    /// </summary>
    /// <param name="status">The refund status word.</param>
    /// <param name="name">The name the warning shows for it.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("rejected", "Rejected")]
    [InlineData("cancelled", "Cancelled")]
    [InlineData("something_new", "Unknown")]
    [InlineData("APPROVED", "Unknown")]
    public async Task RefundAsync_RaisesWhenTheRefundDidNotHappen(string status, string name)
    {
        var harness = HarnessWithoutRefundEndpoint().RefundCreated(status);

        var ex = await Assert.ThrowsAsync<MercadoPagoApiException>(
            () => harness.Gateway.RefundAsync(First, CancellationToken.None));

        Assert.Equal(MercadoPagoFailureKind.RefundNotDone, ex.Kind);
        var warning = harness.Logger.SingleMessage(LogLevel.Warning);
        Assert.Contains(MercadoPagoSamples.PaymentId, warning, StringComparison.Ordinal);
        Assert.Contains($"ended with status {name}", warning, StringComparison.Ordinal);
        Assert.DoesNotContain(GatewayHarness.TestToken, warning, StringComparison.Ordinal);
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
        Assert.Contains("ended with status", harness.Logger.SingleMessage(LogLevel.Warning), StringComparison.Ordinal);
    }

    /// <summary>
    /// When the refunded total already covers the amount, the refund happened earlier: nothing is sent, and the id of
    /// that earlier refund, read from the refunds of the payment, answers instead of the payment id.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_WhenTheRefundedTotalCoversIt_SendsNothingAndAnswersTheEarlierRefundId()
    {
        var harness = HarnessWithoutRefundEndpoint(MercadoPagoSamples.Payment(refunded: "4.00"))
            .RefundsListed(MercadoPagoSamples.RefundEntry(EarlierRefundId));

        var reference = await harness.Gateway.RefundAsync(First, CancellationToken.None);

        Assert.Equal(EarlierRefundId, reference);
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Post, MercadoPagoSamples.RefundsPath));
        Assert.Equal(1, harness.Handler.Count(HttpMethod.Get, MercadoPagoSamples.RefundsPath));
        var note = harness.Logger.SingleMessage(LogLevel.Information);
        Assert.Contains("refund-1", note, StringComparison.Ordinal);
        Assert.Contains(MercadoPagoSamples.PaymentId, note, StringComparison.Ordinal);
    }

    /// <summary>
    /// A payment refunded in full is still found, so a retry of its refund is answered with the refund's own id and no
    /// refund is sent.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_ForAFullyRefundedPayment_AnswersTheRetryWithTheEarlierRefundId()
    {
        var harness = HarnessWithoutRefundEndpoint(MercadoPagoSamples.Payment("refunded", refunded: "10.50"))
            .RefundsListed(MercadoPagoSamples.RefundEntry(EarlierRefundId, amount: "10.50"));

        var reference = await harness.Gateway.RefundAsync(First with { AmountMinor = 1050 }, CancellationToken.None);

        Assert.Equal(EarlierRefundId, reference);
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Post, MercadoPagoSamples.RefundsPath));
    }

    /// <summary>
    /// Among the refunds of the payment only an accepted one of exactly the asked amount is the earlier refund: a
    /// refund of another amount and a rejected one are passed over, and one that is still in process counts.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_FindsTheEarlierRefundByAmountAndStatus()
    {
        var harness = HarnessWithoutRefundEndpoint(MercadoPagoSamples.Payment(refunded: "6.00"))
            .RefundsListed(
                MercadoPagoSamples.RefundEntry("1", amount: "2.00"),
                MercadoPagoSamples.RefundEntry("2", "rejected", "4.00"),
                MercadoPagoSamples.RefundEntry("3", "in_process", "4.00"));

        var reference = await harness.Gateway.RefundAsync(First, CancellationToken.None);

        Assert.Equal("3", reference);
    }

    /// <summary>
    /// When no accepted refund of the amount is listed, the earlier refund cannot be named, so the call throws, sends
    /// nothing and says why in one warning.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_WhenNoEarlierRefundMatches_ThrowsAndSendsNothing()
    {
        var harness = HarnessWithoutRefundEndpoint(MercadoPagoSamples.Payment(refunded: "4.00"))
            .RefundsListed(MercadoPagoSamples.RefundEntry("1", amount: "2.00"));

        var ex = await Assert.ThrowsAsync<MercadoPagoApiException>(
            () => harness.Gateway.RefundAsync(First, CancellationToken.None));

        Assert.Equal(MercadoPagoFailureKind.RefundUnidentified, ex.Kind);
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Post, MercadoPagoSamples.RefundsPath));
        var warning = harness.Logger.SingleMessage(LogLevel.Warning);
        Assert.Contains("0 accepted refunds of 400", warning, StringComparison.Ordinal);
        Assert.Contains("refund-1", warning, StringComparison.Ordinal);
    }

    /// <summary>
    /// When two accepted refunds of the amount are listed, which one belongs to this retry is a guess, so the call
    /// throws and sends nothing.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_WhenTwoEarlierRefundsMatch_ThrowsAndSendsNothing()
    {
        var harness = HarnessWithoutRefundEndpoint(MercadoPagoSamples.Payment(refunded: "8.00"))
            .RefundsListed(MercadoPagoSamples.RefundEntry("1"), MercadoPagoSamples.RefundEntry("2"));

        var ex = await Assert.ThrowsAsync<MercadoPagoApiException>(
            () => harness.Gateway.RefundAsync(First with { AlreadyRefundedMinor = 400 }, CancellationToken.None));

        Assert.Equal(MercadoPagoFailureKind.RefundUnidentified, ex.Kind);
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Post, MercadoPagoSamples.RefundsPath));
        Assert.Contains(
            "2 accepted refunds of 400",
            harness.Logger.SingleMessage(LogLevel.Warning),
            StringComparison.Ordinal);
    }

    /// <summary>A refund listed without an id cannot be named, so it is passed over like no refund at all.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_WhenTheEarlierRefundHasNoId_ThrowsAndSendsNothing()
    {
        var harness = HarnessWithoutRefundEndpoint(MercadoPagoSamples.Payment(refunded: "4.00"))
            .RefundsListed(MercadoPagoSamples.RefundEntry("null"));

        var ex = await Assert.ThrowsAsync<MercadoPagoApiException>(
            () => harness.Gateway.RefundAsync(First, CancellationToken.None));

        Assert.Equal(MercadoPagoFailureKind.RefundUnidentified, ex.Kind);
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Post, MercadoPagoSamples.RefundsPath));
    }

    /// <summary>A failure to list the refunds is raised and nothing is sent, so it is never read as a refund.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_WhenTheRefundsCannotBeListed_RaisesAndSendsNothing()
    {
        var harness = HarnessWithoutRefundEndpoint(MercadoPagoSamples.Payment(refunded: "4.00"));
        harness.Handler.Reply(
            HttpMethod.Get,
            MercadoPagoSamples.RefundsPath,
            HttpStatusCode.ServiceUnavailable,
            MercadoPagoSamples.Error());

        var ex = await Assert.ThrowsAsync<MercadoPagoApiException>(
            () => harness.Gateway.RefundAsync(First, CancellationToken.None));

        Assert.Equal(MercadoPagoFailureKind.Unavailable, ex.Kind);
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Post, MercadoPagoSamples.RefundsPath));
    }

    /// <summary>A refund list that is not an array is raised as an unexpected answer.</summary>
    /// <param name="body">The body of the answer.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("{}")]
    [InlineData("null")]
    [InlineData("<html>maintenance</html>")]
    public async Task RefundAsync_WhenTheRefundListIsNotAnArray_RaisesAnUnexpectedAnswer(string body)
    {
        var harness = HarnessWithoutRefundEndpoint(MercadoPagoSamples.Payment(refunded: "4.00"));
        harness.Handler.Reply(HttpMethod.Get, MercadoPagoSamples.RefundsPath, HttpStatusCode.OK, body);

        var ex = await Assert.ThrowsAsync<MercadoPagoApiException>(
            () => harness.Gateway.RefundAsync(First, CancellationToken.None));

        Assert.Equal(MercadoPagoFailureKind.UnexpectedAnswer, ex.Kind);
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Post, MercadoPagoSamples.RefundsPath));
    }

    /// <summary>
    /// What the host had already recorded is subtracted, so a second refund of the same amount is sent.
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
            First with { AlreadyRefundedMinor = alreadyRefundedMinor },
            CancellationToken.None);

        Assert.Equal(MercadoPagoSamples.RefundId, reference);
        Assert.Equal(1, harness.Handler.Count(HttpMethod.Post, MercadoPagoSamples.RefundsPath));
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Get, MercadoPagoSamples.RefundsPath));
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

    /// <summary>An order with no payment is not refunded.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_RefusesAnOrderWithNoPayment()
    {
        var harness = new GatewayHarness().Payments();

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => harness.Gateway.RefundAsync(First, CancellationToken.None));

        Assert.Equal(0, harness.Handler.Count(HttpMethod.Post, MercadoPagoSamples.RefundsPath));
    }

    /// <summary>
    /// An order with two payments that took money, with a refunded payment beside an approved one, or paid in the other
    /// mode is not refunded: there is no single payment to aim at, or it is not this mode's.
    /// </summary>
    /// <param name="scenario">The name of the scenario.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("two approved payments")]
    [InlineData("an approved payment beside a refunded one")]
    [InlineData("a production payment in test mode")]
    public async Task RefundAsync_RefusesAnAmbiguousOrForeignPayment(string scenario)
    {
        var harness = scenario switch
        {
            "two approved payments" => HarnessWithoutRefundEndpoint(
                MercadoPagoSamples.Payment(), MercadoPagoSamples.Payment(id: "1")),
            "an approved payment beside a refunded one" => HarnessWithoutRefundEndpoint(
                MercadoPagoSamples.Payment(), MercadoPagoSamples.Payment("refunded", id: "1", refunded: "10.50")),
            "a production payment in test mode" => HarnessWithoutRefundEndpoint(
                MercadoPagoSamples.Payment(liveMode: "true")),
            _ => throw new ArgumentOutOfRangeException(nameof(scenario), scenario, "Not a scenario of this test."),
        };

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => harness.Gateway.RefundAsync(First, CancellationToken.None));

        Assert.Equal(0, harness.Handler.Count(HttpMethod.Post, MercadoPagoSamples.RefundsPath));
    }

    /// <summary>An amount that is not positive is refused before Mercado Pago is called.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_RefusesAnAmountThatIsNotPositive()
    {
        var harness = new GatewayHarness();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => harness.Gateway.RefundAsync(First with { AmountMinor = 0 }, CancellationToken.None));

        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>A negative total recorded by the host is refused before Mercado Pago is called.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_RefusesANegativeRecordedTotal()
    {
        var harness = new GatewayHarness();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => harness.Gateway.RefundAsync(First with { AlreadyRefundedMinor = -1 }, CancellationToken.None));

        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>A blank order id is refused before Mercado Pago is called.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_RefusesABlankOrderId()
    {
        var harness = new GatewayHarness();

        await Assert.ThrowsAsync<ArgumentException>(
            () => harness.Gateway.RefundAsync(First with { GatewayOrderId = " " }, CancellationToken.None));

        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>
    /// A refund id that is empty, blank, with a space, a line break, a tab or a non ASCII character is refused before
    /// any call, because the id is what makes a retry safe and must be one stable token.
    /// </summary>
    /// <param name="refundId">The refund id.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("refund 1")]
    [InlineData("refund\n1")]
    [InlineData("refund\r\n1")]
    [InlineData("refund\t1")]
    [InlineData("refund-é")]
    [InlineData("refund-ж")]
    public async Task RefundAsync_RefusesARefundIdThatIsNotOneVisibleAsciiToken(string refundId)
    {
        var harness = new GatewayHarness();

        await Assert.ThrowsAsync<ArgumentException>(
            () => harness.Gateway.RefundAsync(First with { RefundId = refundId }, CancellationToken.None));

        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>A refund id of 65 characters is refused before any call.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_RefusesARefundIdLongerThan64Characters()
    {
        var harness = new GatewayHarness();

        await Assert.ThrowsAsync<ArgumentException>(
            () => harness.Gateway.RefundAsync(First with { RefundId = new string('a', 65) }, CancellationToken.None));

        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>A refund id of exactly 64 visible ASCII characters is accepted.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_AcceptsARefundIdOf64Characters()
    {
        var harness = HarnessWith();

        var reference = await harness.Gateway.RefundAsync(
            First with { RefundId = new string('a', 64) },
            CancellationToken.None);

        Assert.Equal(MercadoPagoSamples.RefundId, reference);
    }

    /// <summary>
    /// A refusal by Mercado Pago is raised with its status, code and request id, and neither the token nor its message
    /// appears in the exception or in the one warning.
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

        Assert.Equal(MercadoPagoFailureKind.Rejected, ex.Kind);
        Assert.Equal(HttpStatusCode.BadRequest, ex.HttpStatus);
        Assert.Equal("bad_request", ex.ErrorCode);
        Assert.Equal("req-7", ex.RequestId);
        Assert.DoesNotContain(GatewayHarness.TestToken, ex.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("secret detail", ex.ToString(), StringComparison.Ordinal);
        var warning = harness.Logger.SingleMessage(LogLevel.Warning);
        Assert.Contains(
            "create refund answered HTTP 400 bad_request (request id req-7)",
            warning,
            StringComparison.Ordinal);
        Assert.DoesNotContain("secret detail", warning, StringComparison.Ordinal);
    }

    /// <summary>A currency with no decimals is refunded as a whole number.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_InACurrencyWithoutDecimals_SendsAWholeAmount()
    {
        var harness = GatewayHarness
            .With(MercadoPagoConfigKeys.Currency, "CLP")
            .Payments(MercadoPagoSamples.Payment(currency: "CLP", amount: "1050"))
            .RefundCreated();

        await harness.Gateway.RefundAsync(First with { AmountMinor = 1050 }, CancellationToken.None);

        using var body = JsonDocument.Parse(harness.Handler.Requests.Single(r => r.Method == HttpMethod.Post).Body);
        Assert.Equal(1050m, body.RootElement.GetProperty("amount").GetDecimal());
    }

    /// <summary>
    /// A refund that carries the transaction id the host recorded reads that one payment by its id and sends the
    /// refund against it, without searching the payments of the order.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_WithTheTransactionId_ReadsThatPaymentAndNeverSearches()
    {
        var harness = new GatewayHarness().PaymentRead(MercadoPagoSamples.Payment()).RefundCreated();

        var reference = await harness.Gateway.RefundAsync(
            First with { TransactionId = MercadoPagoSamples.PaymentId },
            CancellationToken.None);

        Assert.Equal(MercadoPagoSamples.RefundId, reference);
        Assert.Equal(1, harness.Handler.Count(HttpMethod.Get, MercadoPagoSamples.PaymentPath));
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Get, MercadoPagoSamples.SearchPath));
        var sent = Assert.Single(harness.Handler.Requests, r => r.Method == HttpMethod.Post);
        Assert.Equal(MercadoPagoSamples.RefundsPath, sent.Path);
        Assert.Equal(FirstKey, sent.Headers[MercadoPagoSamples.IdempotencyHeader]);
    }

    /// <summary>
    /// A refund without a transaction id, or with a blank one, still finds the payment through the search, as for a
    /// payment recorded before the host kept the id.
    /// </summary>
    /// <param name="transactionId">The transaction id the host handed back.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    public async Task RefundAsync_WithoutATransactionId_StillSearchesTheOrder(string? transactionId)
    {
        var harness = HarnessWith();

        var reference = await harness.Gateway.RefundAsync(
            First with { TransactionId = transactionId },
            CancellationToken.None);

        Assert.Equal(MercadoPagoSamples.RefundId, reference);
        Assert.Equal(1, harness.Handler.Count(HttpMethod.Get, MercadoPagoSamples.SearchPath));
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Get, MercadoPagoSamples.PaymentPath));
    }

    /// <summary>
    /// A payment that was read by its id but is not the order's own, belongs to the other mode, or took no money is not
    /// refunded: it must check out exactly as a payment found through the search.
    /// </summary>
    /// <param name="payment">The payment, as a JSON object.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(
        "{\"id\":1234567890,\"status\":\"approved\",\"external_reference\":\"INV-9999\",\"currency_id\":\"ARS\"}")]
    [InlineData(
        "{\"id\":1234567890,\"status\":\"pending\",\"external_reference\":\"INV-1001\",\"currency_id\":\"ARS\"}")]
    [InlineData(
        "{\"id\":1234567890,\"status\":\"approved\",\"external_reference\":\"INV-1001\",\"currency_id\":\"ARS\","
        + "\"transaction_amount\":10.50,\"transaction_amount_refunded\":0,\"live_mode\":true}")]
    public async Task RefundAsync_WithTheTransactionId_RefusesAPaymentThatDoesNotCheckOut(string payment)
    {
        var harness = new GatewayHarness().PaymentRead(payment);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => harness.Gateway.RefundAsync(
                First with { TransactionId = MercadoPagoSamples.PaymentId },
                CancellationToken.None));

        Assert.Equal(0, harness.Handler.Count(HttpMethod.Post, MercadoPagoSamples.RefundsPath));
    }

    /// <summary>
    /// A retry of a refund whose payment was read by its id is answered with the earlier refund's id once the refunded
    /// total covers it, and nothing is sent.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_WithTheTransactionId_AnswersTheEarlierRefundOfARetry()
    {
        var harness = new GatewayHarness()
            .PaymentRead(MercadoPagoSamples.Payment(refunded: "4.00"))
            .RefundsListed(MercadoPagoSamples.RefundEntry(EarlierRefundId));

        var reference = await harness.Gateway.RefundAsync(
            First with { TransactionId = MercadoPagoSamples.PaymentId },
            CancellationToken.None);

        Assert.Equal(EarlierRefundId, reference);
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Post, MercadoPagoSamples.RefundsPath));
    }

    /// <summary>An approved refund is completed, with the reference of Mercado Pago's refund.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task StartRefundAsync_ForAnApprovedRefund_IsCompleted()
    {
        var harness = HarnessWith();

        var result = await harness.Gateway.StartRefundAsync(First, CancellationToken.None);

        Assert.Equal(PaymentRefundState.Completed, result.State);
        Assert.Equal(MercadoPagoSamples.RefundId, result.GatewayReference);
    }

    /// <summary>A refund that Mercado Pago is still processing is pending, not failed and not done.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task StartRefundAsync_ForARefundBeingProcessed_IsPending()
    {
        var harness = HarnessWithoutRefundEndpoint().RefundCreated("in_process");

        var result = await harness.Gateway.StartRefundAsync(First, CancellationToken.None);

        Assert.Equal(PaymentRefundState.Pending, result.State);
        Assert.Equal(MercadoPagoSamples.RefundId, result.GatewayReference);
    }

    /// <summary>A retry whose refund happened earlier answers the earlier refund with its own state.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task StartRefundAsync_WhenTheRefundHappenedEarlier_AnswersTheStateOfTheEarlierRefund()
    {
        var harness = HarnessWithoutRefundEndpoint(MercadoPagoSamples.Payment(refunded: "4.00"))
            .RefundsListed(MercadoPagoSamples.RefundEntry(EarlierRefundId, "in_process"));

        var result = await harness.Gateway.StartRefundAsync(First, CancellationToken.None);

        Assert.Equal(PaymentRefundState.Pending, result.State);
        Assert.Equal(EarlierRefundId, result.GatewayReference);
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Post, MercadoPagoSamples.RefundsPath));
    }

    /// <summary>
    /// A started refund is read again by its reference, and each documented status word maps to one state.
    /// </summary>
    /// <param name="status">The status word of the refund.</param>
    /// <param name="expected">The expected state name.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("approved", "Completed")]
    [InlineData("in_process", "Pending")]
    [InlineData("rejected", "Failed")]
    [InlineData("cancelled", "Failed")]
    public async Task GetRefundStateAsync_MapsTheStatusOfTheListedRefund(string status, string expected)
    {
        var harness = HarnessWithoutRefundEndpoint()
            .RefundsListed(
                MercadoPagoSamples.RefundEntry(EarlierRefundId),
                MercadoPagoSamples.RefundEntry(MercadoPagoSamples.RefundId, status));

        var result = await harness.Gateway.GetRefundStateAsync(
            First,
            MercadoPagoSamples.RefundId,
            CancellationToken.None);

        Assert.Equal(expected, result.State.ToString());
        Assert.Equal(MercadoPagoSamples.RefundId, result.GatewayReference);
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Post, MercadoPagoSamples.RefundsPath));
    }

    /// <summary>A reference Mercado Pago does not list, or a status this plugin does not know, throws.</summary>
    /// <param name="listedStatus">The status word of the listed refund, or null for an unlisted reference.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(null)]
    [InlineData("something_new")]
    public async Task GetRefundStateAsync_WhenTheStateIsUnknown_Throws(string? listedStatus)
    {
        var harness = HarnessWithoutRefundEndpoint()
            .RefundsListed(
                listedStatus is null
                    ? MercadoPagoSamples.RefundEntry(EarlierRefundId)
                    : MercadoPagoSamples.RefundEntry(MercadoPagoSamples.RefundId, listedStatus));

        await Assert.ThrowsAsync<MercadoPagoApiException>(
            () => harness.Gateway.GetRefundStateAsync(First, MercadoPagoSamples.RefundId, CancellationToken.None));
    }
}
