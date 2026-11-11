using System.Net;
using Hostpanel.Sdk.Plugins.Enums;
using Innovayse.Hostpanel.Plugins.MercadoPago.Domain.Enums;
using Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure.Exceptions;
using Innovayse.Hostpanel.Plugins.MercadoPago.Tests.Support;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Tests.Application;

/// <summary>Reading the status of an order from the payments Mercado Pago holds for it.</summary>
public sealed class MercadoPagoGetStatusTests
{
    /// <summary>
    /// Payments that Mercado Pago calls taken but whose answer cannot be trusted; each must stay pending with a
    /// warning.
    /// </summary>
    public static IEnumerable<object[]> UnusablePayments =>
    [
        [MercadoPagoSamples.Payment(amount: "10.005")],
        [MercadoPagoSamples.Payment(amount: "0")],
        [MercadoPagoSamples.Payment(amount: "-10.50")],
        [MercadoPagoSamples.Payment(amount: "null")],
        [MercadoPagoSamples.Payment(amount: "\"10.50\"")],
        [MercadoPagoSamples.Payment(amount: "1E+30")],
        [MercadoPagoSamples.Payment(amount: "92233720368547758.08")],
        [MercadoPagoSamples.Payment(currency: "USD")],
        [MercadoPagoSamples.Payment(currency: "XXX")],
        [MercadoPagoSamples.Payment(reference: "INV-9999")],
        [MercadoPagoSamples.Payment(liveMode: "true")],
        [MercadoPagoSamples.Payment(liveMode: "null")],
        [MercadoPagoSamples.Payment(id: "null")],
        [MercadoPagoSamples.Payment(id: "1.5")],
    ];

    /// <summary>Builds a harness whose payment search answers with the given payments.</summary>
    /// <param name="payments">The payments, as JSON objects.</param>
    /// <returns>The harness.</returns>
    private static GatewayHarness HarnessWith(params string[] payments)
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get, MercadoPagoSamples.SearchPath, HttpStatusCode.OK, MercadoPagoSamples.Search(payments));
        return harness;
    }

    /// <summary>
    /// An approved payment of the order is paid, with its id, its amount in minor units and its currency for the host
    /// to check.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_ForAnApprovedPayment_IsPaidWithTheAmountAndTheCurrency()
    {
        var harness = HarnessWith(MercadoPagoSamples.Payment());

        var status = await harness.Gateway.GetStatusAsync(MercadoPagoSamples.OrderReference, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Paid, status.State);
        Assert.Equal(MercadoPagoSamples.PaymentId, status.TransactionId);
        Assert.Equal("approved", status.RawStatus);
        Assert.Equal(1050L, status.AmountMinor);
        Assert.Equal("032", status.Currency);
        Assert.Empty(harness.Logger.Entries);
    }

    /// <summary>
    /// The search asks for the order's reference, newest payment first, on one page, with the bearer token.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_SearchesByTheExternalReference()
    {
        var harness = HarnessWith();

        await harness.Gateway.GetStatusAsync("INV 1&x=2", CancellationToken.None);

        var sent = Assert.Single(harness.Handler.Requests);
        Assert.Equal(HttpMethod.Get, sent.Method);
        Assert.Equal("api.mercadopago.com", sent.Host);
        Assert.Equal("Bearer " + GatewayHarness.TestToken, sent.Headers["Authorization"]);
        Assert.StartsWith("?external_reference=INV%201%26x%3D2&", sent.Query, StringComparison.Ordinal);
        Assert.Contains("sort=date_created&criteria=desc&limit=50", sent.Query, StringComparison.Ordinal);
    }

    /// <summary>Amounts are read exactly, whatever the digits Mercado Pago writes.</summary>
    /// <param name="amount">The amount as the JSON number.</param>
    /// <param name="expected">The expected minor units.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("10.5", 1050L)]
    [InlineData("10.50", 1050L)]
    [InlineData("0.01", 1L)]
    [InlineData("1E1", 1000L)]
    [InlineData("92233720368547758.07", long.MaxValue)]
    public async Task GetStatusAsync_ReadsTheAmountExactly(string amount, long expected)
    {
        var harness = HarnessWith(MercadoPagoSamples.Payment(amount: amount));

        var status = await harness.Gateway.GetStatusAsync(MercadoPagoSamples.OrderReference, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Paid, status.State);
        Assert.Equal(expected, status.AmountMinor);
    }

    /// <summary>A currency with no decimals reports the whole amount.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_InACurrencyWithoutDecimals_ReportsTheWholeAmount()
    {
        var harness = new GatewayHarness(new Dictionary<string, string?> { [MercadoPagoConfigKeys.Currency] = "CLP" });
        harness.Handler.Reply(
            HttpMethod.Get,
            MercadoPagoSamples.SearchPath,
            HttpStatusCode.OK,
            MercadoPagoSamples.Search(MercadoPagoSamples.Payment(currency: "CLP", amount: "1050")));

        var status = await harness.Gateway.GetStatusAsync(MercadoPagoSamples.OrderReference, CancellationToken.None);

        Assert.Equal(1050L, status.AmountMinor);
        Assert.Equal("152", status.Currency);
    }

    /// <summary>A rejected attempt before the approved one does not hide the payment.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_IgnoresRejectedAttempts_WhenAnotherPaymentIsApproved()
    {
        var harness = HarnessWith(MercadoPagoSamples.Payment(), MercadoPagoSamples.Payment("rejected", id: "1"));

        var status = await harness.Gateway.GetStatusAsync(MercadoPagoSamples.OrderReference, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Paid, status.State);
        Assert.Equal(MercadoPagoSamples.PaymentId, status.TransactionId);
    }

    /// <summary>In live mode a production payment is paid.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_InLiveMode_IsPaidForAProductionPayment()
    {
        var harness = new GatewayHarness(new Dictionary<string, string?> { [MercadoPagoConfigKeys.Mode] = "live" });
        harness.Handler.Reply(
            HttpMethod.Get,
            MercadoPagoSamples.SearchPath,
            HttpStatusCode.OK,
            MercadoPagoSamples.Search(MercadoPagoSamples.Payment(liveMode: "true")));

        var status = await harness.Gateway.GetStatusAsync(MercadoPagoSamples.OrderReference, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Paid, status.State);
        Assert.Equal("Bearer " + GatewayHarness.LiveToken, harness.Handler.Requests.Single().Headers["Authorization"]);
    }

    /// <summary>In live mode a test payment is kept pending with a warning, so the two modes can never mix.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_InLiveMode_KeepsATestPaymentPending()
    {
        var harness = new GatewayHarness(new Dictionary<string, string?> { [MercadoPagoConfigKeys.Mode] = "live" });
        harness.Handler.Reply(
            HttpMethod.Get,
            MercadoPagoSamples.SearchPath,
            HttpStatusCode.OK,
            MercadoPagoSamples.Search(MercadoPagoSamples.Payment(liveMode: "false")));

        var status = await harness.Gateway.GetStatusAsync(MercadoPagoSamples.OrderReference, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Pending, status.State);
        Assert.Equal(LogLevel.Warning, Assert.Single(harness.Logger.Entries).Level);
    }

    /// <summary>
    /// A payment that cannot be trusted is pending, hands the host no id and no amount, and writes one warning that
    /// names the order and no secret.
    /// </summary>
    /// <param name="payment">The payment, as a JSON object.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [MemberData(nameof(UnusablePayments))]
    public async Task GetStatusAsync_ForAPaymentThatDoesNotCheckOut_StaysPendingWithAWarning(string payment)
    {
        var harness = HarnessWith(payment);

        var status = await harness.Gateway.GetStatusAsync(MercadoPagoSamples.OrderReference, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Pending, status.State);
        Assert.Null(status.TransactionId);
        Assert.Null(status.AmountMinor);
        Assert.Null(status.Currency);
        var warning = Assert.Single(harness.Logger.Entries);
        Assert.Equal(LogLevel.Warning, warning.Level);
        Assert.Contains(MercadoPagoSamples.OrderReference, warning.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(GatewayHarness.TestToken, warning.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// Two payments that both took money cannot be told apart, so the order stays pending with a warning.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_ForTwoApprovedPayments_StaysPendingWithAWarning()
    {
        var harness = HarnessWith(MercadoPagoSamples.Payment(), MercadoPagoSamples.Payment(id: "1"));

        var status = await harness.Gateway.GetStatusAsync(MercadoPagoSamples.OrderReference, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Pending, status.State);
        Assert.Null(status.TransactionId);
        Assert.Equal(LogLevel.Warning, Assert.Single(harness.Logger.Entries).Level);
    }

    /// <summary>A payment refunded in full no longer holds the money, so it is pending without a warning.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_ForAFullyRefundedPayment_IsPending()
    {
        var harness = HarnessWith(MercadoPagoSamples.Payment("refunded", refunded: "10.50"));

        var status = await harness.Gateway.GetStatusAsync(MercadoPagoSamples.OrderReference, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Pending, status.State);
        Assert.Equal("refunded", status.RawStatus);
        Assert.Null(status.TransactionId);
        Assert.Empty(harness.Logger.Entries);
    }

    /// <summary>
    /// Every status that is not a payment is pending, a rejected or cancelled one included: the payer can pay again on
    /// the same page, so the plugin never declines.
    /// </summary>
    /// <param name="raw">The status word.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("pending")]
    [InlineData("in_process")]
    [InlineData("in_mediation")]
    [InlineData("authorized")]
    [InlineData("rejected")]
    [InlineData("cancelled")]
    [InlineData("charged_back")]
    [InlineData("something_new")]
    public async Task GetStatusAsync_ForAnyOtherStatus_IsPendingAndNeverDeclined(string raw)
    {
        var harness = HarnessWith(MercadoPagoSamples.Payment(raw));

        var status = await harness.Gateway.GetStatusAsync(MercadoPagoSamples.OrderReference, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Pending, status.State);
        Assert.Equal(raw, status.RawStatus);
        Assert.Null(status.TransactionId);
        Assert.Null(status.AmountMinor);
        Assert.Empty(harness.Logger.Entries);
    }

    /// <summary>An order nobody has paid yet is pending, not declined and not an error.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_WhenThereIsNoPaymentYet_IsPending()
    {
        var harness = HarnessWith();

        var status = await harness.Gateway.GetStatusAsync(MercadoPagoSamples.OrderReference, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Pending, status.State);
        Assert.Null(status.RawStatus);
    }

    /// <summary>
    /// An outage, a rate limit, a refused token and a 404 are raised so the host asks again; none of them is read as a
    /// declined payment.
    /// </summary>
    /// <param name="code">The HTTP status.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(500)]
    [InlineData(503)]
    [InlineData(429)]
    [InlineData(401)]
    [InlineData(404)]
    public async Task GetStatusAsync_RaisesAFailureStatus_NeverDeclines(int code)
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get, MercadoPagoSamples.SearchPath, (HttpStatusCode)code, MercadoPagoSamples.Error("not_found"));

        var ex = await Assert.ThrowsAsync<MercadoPagoApiException>(
            () => harness.Gateway.GetStatusAsync(MercadoPagoSamples.OrderReference, CancellationToken.None));

        Assert.Equal(MercadoPagoFailureKind.Refused, ex.Kind);
        Assert.Equal((HttpStatusCode)code, ex.HttpStatus);
    }

    /// <summary>
    /// A broken connection is a transport failure that is raised, and its own message is not repeated.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_RaisesABrokenConnectionAsATransportFailure()
    {
        var harness = new GatewayHarness();
        harness.Handler.Fail(HttpMethod.Get, MercadoPagoSamples.SearchPath, new HttpRequestException("secret detail"));

        var ex = await Assert.ThrowsAsync<MercadoPagoApiException>(
            () => harness.Gateway.GetStatusAsync(MercadoPagoSamples.OrderReference, CancellationToken.None));

        Assert.Equal(MercadoPagoFailureKind.Transport, ex.Kind);
        Assert.DoesNotContain("secret detail", ex.Message, StringComparison.Ordinal);
    }

    /// <summary>A timeout the caller did not ask for is a transport failure that is raised.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_RaisesATimeoutAsATransportFailure()
    {
        var harness = new GatewayHarness();
        harness.Handler.Fail(HttpMethod.Get, MercadoPagoSamples.SearchPath, new TaskCanceledException());

        var ex = await Assert.ThrowsAsync<MercadoPagoApiException>(
            () => harness.Gateway.GetStatusAsync(MercadoPagoSamples.OrderReference, CancellationToken.None));

        Assert.Equal(MercadoPagoFailureKind.Transport, ex.Kind);
    }

    /// <summary>A search that holds more payments than the page cannot prove a payment and is raised.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_RaisesWhenTheSearchIsIncomplete()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get,
            MercadoPagoSamples.SearchPath,
            HttpStatusCode.OK,
            MercadoPagoSamples.Search(51, MercadoPagoSamples.Payment()));

        var ex = await Assert.ThrowsAsync<MercadoPagoApiException>(
            () => harness.Gateway.GetStatusAsync(MercadoPagoSamples.OrderReference, CancellationToken.None));

        Assert.Equal(MercadoPagoFailureKind.IncompletePaymentList, ex.Kind);
    }

    /// <summary>An answer that is not the expected JSON is raised, never read as pending or paid.</summary>
    /// <param name="body">The body of the answer.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("<html>maintenance</html>")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("")]
    public async Task GetStatusAsync_RaisesAnAnswerThatIsNotTheExpectedJson(string body)
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, MercadoPagoSamples.SearchPath, HttpStatusCode.OK, body);

        var ex = await Assert.ThrowsAsync<MercadoPagoApiException>(
            () => harness.Gateway.GetStatusAsync(MercadoPagoSamples.OrderReference, CancellationToken.None));

        Assert.Equal(MercadoPagoFailureKind.UnexpectedAnswer, ex.Kind);
    }

    /// <summary>A blank order id is refused before Mercado Pago is called.</summary>
    /// <param name="orderId">The order id.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public async Task GetStatusAsync_RefusesABlankOrderId(string orderId)
    {
        var harness = new GatewayHarness();

        await Assert.ThrowsAsync<ArgumentException>(
            () => harness.Gateway.GetStatusAsync(orderId, CancellationToken.None));

        Assert.Empty(harness.Handler.Requests);
    }
}
