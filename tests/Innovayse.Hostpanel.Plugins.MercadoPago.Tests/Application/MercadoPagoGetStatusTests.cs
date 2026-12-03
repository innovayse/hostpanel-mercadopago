using System.Net;
using Hostpanel.Sdk.Plugins.Enums;
using Innovayse.Hostpanel.Plugins.MercadoPago.Domain.Enums;
using Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure.Exceptions;
using Innovayse.Hostpanel.Plugins.MercadoPago.Tests.Support;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Tests.Application;

/// <summary>Reading the status of an order from the payments and checkout pages Mercado Pago holds for it.</summary>
public sealed class MercadoPagoGetStatusTests
{
    /// <summary>
    /// Payments that Mercado Pago calls taken but whose answer cannot be trusted; each must stay pending and write a
    /// warning that names the order.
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
        [MercadoPagoSamples.Payment(currency: "ars")],
        [MercadoPagoSamples.Payment(reference: "INV-9999")],
        [MercadoPagoSamples.Payment(liveMode: "true")],
        [MercadoPagoSamples.Payment(liveMode: "null")],
        [MercadoPagoSamples.Payment(id: "null")],
        [MercadoPagoSamples.Payment(id: "1.5")],
    ];

    /// <summary>Builds a harness whose search answers with the given payments and whose page is payable.</summary>
    /// <param name="payments">The payments, as JSON objects.</param>
    /// <returns>The harness.</returns>
    private static GatewayHarness HarnessWith(params string[] payments)
    {
        return new GatewayHarness()
            .Payments(payments)
            .Preferences(MercadoPagoSamples.PreferenceEntry(MercadoPagoSamples.FutureExpiry));
    }

    /// <summary>Builds a harness whose search answers with the given payments and whose page has expired.</summary>
    /// <param name="payments">The payments, as JSON objects.</param>
    /// <returns>The harness.</returns>
    private static GatewayHarness ExpiredHarnessWith(params string[] payments)
    {
        return new GatewayHarness()
            .Payments(payments)
            .Preferences(MercadoPagoSamples.PreferenceEntry(MercadoPagoSamples.PastExpiry));
    }

    /// <summary>
    /// An approved payment of the order is paid, with its id, its amount in minor units and its currency for the host
    /// to check against the invoice.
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
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Get, MercadoPagoSamples.PreferenceSearchPath));
    }

    /// <summary>
    /// The search asks for the order's reference, newest payment first, on one page, with the bearer token.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_SearchesByTheExternalReference()
    {
        var harness = HarnessWith(MercadoPagoSamples.Payment());

        await harness.Gateway.GetStatusAsync("INV 1&x=2", CancellationToken.None);

        var sent = Assert.Single(harness.Handler.Requests);
        Assert.Equal(HttpMethod.Get, sent.Method);
        Assert.Equal("api.mercadopago.com", sent.Host);
        Assert.Equal(GatewayHarness.TestAuthorization, sent.Headers["Authorization"]);
        Assert.StartsWith("?external_reference=INV%201%26x%3D2&", sent.Query, StringComparison.Ordinal);
        Assert.Contains("sort=date_created&criteria=desc&limit=50", sent.Query, StringComparison.Ordinal);
    }

    /// <summary>The preference search asks for the order's reference, escaped, on one page.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_SearchesThePreferencesByTheExternalReference()
    {
        var harness = HarnessWith();

        await harness.Gateway.GetStatusAsync("INV 1&x=2", CancellationToken.None);

        var sent = harness.Handler.Requests.Single(r => r.Path == MercadoPagoSamples.PreferenceSearchPath);
        Assert.Equal(GatewayHarness.TestAuthorization, sent.Headers["Authorization"]);
        Assert.Equal("?external_reference=INV%201%26x%3D2&limit=50", sent.Query);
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
        var harness = GatewayHarness
            .With(MercadoPagoConfigKeys.Currency, "CLP")
            .Payments(MercadoPagoSamples.Payment(currency: "CLP", amount: "1050"));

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
        var harness = GatewayHarness
            .With(MercadoPagoConfigKeys.Mode, "live")
            .Payments(MercadoPagoSamples.Payment(liveMode: "true"));

        var status = await harness.Gateway.GetStatusAsync(MercadoPagoSamples.OrderReference, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Paid, status.State);
        harness.AssertEveryCallUsed(GatewayHarness.LiveAuthorization);
    }

    /// <summary>In live mode a test payment is kept pending with a warning, so the two modes can never mix.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_InLiveMode_KeepsATestPaymentPending()
    {
        var harness = GatewayHarness
            .With(MercadoPagoConfigKeys.Mode, "live")
            .Payments(MercadoPagoSamples.Payment(liveMode: "false"));

        var status = await harness.Gateway.GetStatusAsync(MercadoPagoSamples.OrderReference, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Pending, status.State);
        var warning = harness.Logger.SingleMessage(LogLevel.Warning);
        Assert.Contains(MercadoPagoSamples.OrderReference, warning, StringComparison.Ordinal);
        Assert.Contains("kept pending", warning, StringComparison.Ordinal);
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
        var warning = harness.Logger.SingleMessage(LogLevel.Warning);
        Assert.Contains(MercadoPagoSamples.OrderReference, warning, StringComparison.Ordinal);
        Assert.DoesNotContain(GatewayHarness.TestToken, warning, StringComparison.Ordinal);
    }

    /// <summary>
    /// Two payments that both took money cannot be told apart, so the order stays pending with a warning that names the
    /// order it was asked about.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_ForTwoApprovedPayments_StaysPendingWithAWarning()
    {
        var harness = HarnessWith(MercadoPagoSamples.Payment(), MercadoPagoSamples.Payment(id: "1"));

        var status = await harness.Gateway.GetStatusAsync(MercadoPagoSamples.OrderReference, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Pending, status.State);
        Assert.Null(status.TransactionId);
        Assert.Contains(
            MercadoPagoSamples.OrderReference,
            harness.Logger.SingleMessage(LogLevel.Warning),
            StringComparison.Ordinal);
    }

    /// <summary>
    /// A payment refunded in full no longer holds the money, so it is declined, as the host's contract says of a
    /// refunded payment, without a warning and without asking for the checkout pages.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_ForAFullyRefundedPayment_IsDeclined()
    {
        var harness = HarnessWith(MercadoPagoSamples.Payment("refunded", refunded: "10.50"));

        var status = await harness.Gateway.GetStatusAsync(MercadoPagoSamples.OrderReference, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Declined, status.State);
        Assert.Equal("refunded", status.RawStatus);
        Assert.Null(status.TransactionId);
        Assert.Empty(harness.Logger.Entries);
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Get, MercadoPagoSamples.PreferenceSearchPath));
    }

    /// <summary>A refunded payment that does not check out is not trusted and stays pending with a warning.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_ForARefundedPaymentOfAnotherOrder_StaysPendingWithAWarning()
    {
        var harness = HarnessWith(MercadoPagoSamples.Payment("refunded", reference: "INV-9999", refunded: "10.50"));

        var status = await harness.Gateway.GetStatusAsync(MercadoPagoSamples.OrderReference, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Pending, status.State);
        Assert.Contains(
            MercadoPagoSamples.OrderReference,
            harness.Logger.SingleMessage(LogLevel.Warning),
            StringComparison.Ordinal);
    }

    /// <summary>
    /// A refund followed by a second payment of the same order is paid by the second payment: the refunded one is
    /// history and does not hold the order pending for ever.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_ForARefundThenANewApprovedPayment_IsPaidByTheNewOne()
    {
        var harness = HarnessWith(
            MercadoPagoSamples.Payment(id: "2222"),
            MercadoPagoSamples.Payment("refunded", refunded: "10.50"));

        var status = await harness.Gateway.GetStatusAsync(MercadoPagoSamples.OrderReference, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Paid, status.State);
        Assert.Equal("2222", status.TransactionId);
        Assert.Empty(harness.Logger.Entries);
    }

    /// <summary>
    /// Every payment of the order was refunded in full: the money is back, so once the checkout pages have expired the
    /// order is declined, and while a page can still be paid it stays pending. The status carries no payment id.
    /// </summary>
    /// <param name="expired">Whether the checkout page has expired.</param>
    /// <param name="state">The name of the expected state.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(true, "Declined")]
    [InlineData(false, "Pending")]
    public async Task GetStatusAsync_ForSeveralPaymentsRefundedInFull_IsDeclinedOnceThePagesHaveExpired(
        bool expired,
        string state)
    {
        var payments = new[]
        {
            MercadoPagoSamples.Payment("refunded", refunded: "10.50", id: "1"),
            MercadoPagoSamples.Payment("refunded", refunded: "10.50", id: "2"),
        };
        var harness = expired ? ExpiredHarnessWith(payments) : HarnessWith(payments);

        var status = await harness.Gateway.GetStatusAsync(MercadoPagoSamples.OrderReference, CancellationToken.None);

        Assert.Equal(Enum.Parse<GatewayPaymentState>(state), status.State);
        Assert.Null(status.TransactionId);
        Assert.Equal(1, harness.Handler.Count(HttpMethod.Get, MercadoPagoSamples.PreferenceSearchPath));
    }

    /// <summary>
    /// A refunded payment beside one that may still end in money keeps the order pending, even when the pages have
    /// expired, and a refunded payment beside a failed attempt does not.
    /// </summary>
    /// <param name="other">The status word of the other payment.</param>
    /// <param name="state">The name of the expected state.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("in_process", "Pending")]
    [InlineData("pending", "Pending")]
    [InlineData("rejected", "Declined")]
    [InlineData("cancelled", "Declined")]
    public async Task GetStatusAsync_ForTwoRefundedPaymentsAndAnotherAttempt_FollowsTheOtherAttempt(
        string other,
        string state)
    {
        var harness = ExpiredHarnessWith(
            MercadoPagoSamples.Payment("refunded", refunded: "10.50", id: "1"),
            MercadoPagoSamples.Payment("refunded", refunded: "10.50", id: "2"),
            MercadoPagoSamples.Payment(other, id: "3"));

        var status = await harness.Gateway.GetStatusAsync(MercadoPagoSamples.OrderReference, CancellationToken.None);

        Assert.Equal(Enum.Parse<GatewayPaymentState>(state), status.State);
    }

    /// <summary>
    /// Several refunded payments of which one does not check out are not trusted: the order stays pending with a
    /// warning, and is not declined even though the pages have expired.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_ForSeveralRefundedPayments_OneOfAnotherOrder_StaysPendingWithAWarning()
    {
        var harness = ExpiredHarnessWith(
            MercadoPagoSamples.Payment("refunded", refunded: "10.50", id: "1"),
            MercadoPagoSamples.Payment("refunded", reference: "INV-9999", refunded: "10.50", id: "2"));

        var status = await harness.Gateway.GetStatusAsync(MercadoPagoSamples.OrderReference, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Pending, status.State);
        Assert.Contains(
            MercadoPagoSamples.OrderReference,
            harness.Logger.SingleMessage(LogLevel.Warning),
            StringComparison.Ordinal);
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Get, MercadoPagoSamples.PreferenceSearchPath));
    }

    /// <summary>
    /// A checkout page that expired less than the grace period ago can still be finished by a payer who opened it in
    /// time, so the order stays pending, and it is declined once the grace period has passed on the clock.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_WaitsOutTheGracePeriodAfterThePageExpired_ThenDeclines()
    {
        var harness = new GatewayHarness()
            .Payments()
            .Preferences(MercadoPagoSamples.PreferenceEntry(MercadoPagoSamples.JustExpired));

        var during = await harness.Gateway.GetStatusAsync(MercadoPagoSamples.OrderReference, CancellationToken.None);
        harness.Clock.Advance(TimeSpan.FromMinutes(31));
        var after = await harness.Gateway.GetStatusAsync(MercadoPagoSamples.OrderReference, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Pending, during.State);
        Assert.Equal(GatewayPaymentState.Declined, after.State);
    }

    /// <summary>
    /// The raw status handed to the host is bounded: a word that is not a short identifier is dropped whole, so a line
    /// break or a long text never reaches the host's log, while a status the plugin does not know is still reported.
    /// </summary>
    /// <param name="raw">The status word as Mercado Pago wrote it, inside JSON text.</param>
    /// <param name="expected">The raw status the host gets; <see langword="null"/> for none.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("something_new", "something_new")]
    [InlineData("bad\\nINFO forged", null)]
    [InlineData("two words", null)]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", null)]
    public async Task GetStatusAsync_BoundsTheRawStatusItHandsToTheHost(string raw, string? expected)
    {
        var harness = HarnessWith(MercadoPagoSamples.Payment(raw));

        var status = await harness.Gateway.GetStatusAsync(MercadoPagoSamples.OrderReference, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Pending, status.State);
        Assert.Equal(expected, status.RawStatus);
    }

    /// <summary>
    /// A payment that may still end in money keeps the order pending, even when every checkout page has expired, and
    /// the pages are not even asked for.
    /// </summary>
    /// <param name="raw">The status word.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("pending")]
    [InlineData("in_process")]
    [InlineData("in_mediation")]
    [InlineData("authorized")]
    [InlineData("something_new")]
    [InlineData("APPROVED")]
    public async Task GetStatusAsync_ForAPaymentThatCanStillEndInMoney_IsPending(string raw)
    {
        var harness = ExpiredHarnessWith(MercadoPagoSamples.Payment(raw));

        var status = await harness.Gateway.GetStatusAsync(MercadoPagoSamples.OrderReference, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Pending, status.State);
        Assert.Equal(raw, status.RawStatus);
        Assert.Null(status.TransactionId);
        Assert.Null(status.AmountMinor);
        Assert.Empty(harness.Logger.Entries);
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Get, MercadoPagoSamples.PreferenceSearchPath));
    }

    /// <summary>
    /// A failed attempt leaves the order pending while the checkout page can still be paid: the payer may try again on
    /// the same page.
    /// </summary>
    /// <param name="raw">The status word.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("rejected")]
    [InlineData("cancelled")]
    [InlineData("charged_back")]
    public async Task GetStatusAsync_ForAFailedAttempt_IsPending_WhileThePageCanBePaid(string raw)
    {
        var harness = HarnessWith(MercadoPagoSamples.Payment(raw));

        var status = await harness.Gateway.GetStatusAsync(MercadoPagoSamples.OrderReference, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Pending, status.State);
        Assert.Equal(raw, status.RawStatus);
        Assert.Null(status.TransactionId);
        Assert.Empty(harness.Logger.Entries);
        Assert.Equal(1, harness.Handler.Count(HttpMethod.Get, MercadoPagoSamples.PreferenceSearchPath));
    }

    /// <summary>
    /// A failed attempt is declined once every checkout page of the order has expired: nobody can pay any more, and the
    /// decision is written down as one information line.
    /// </summary>
    /// <param name="raw">The status word.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("rejected")]
    [InlineData("cancelled")]
    [InlineData("charged_back")]
    public async Task GetStatusAsync_ForAFailedAttempt_IsDeclined_OnceThePageHasExpired(string raw)
    {
        var harness = ExpiredHarnessWith(MercadoPagoSamples.Payment(raw));

        var status = await harness.Gateway.GetStatusAsync(MercadoPagoSamples.OrderReference, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Declined, status.State);
        Assert.Equal(raw, status.RawStatus);
        Assert.Null(status.TransactionId);
        var note = harness.Logger.SingleMessage(LogLevel.Information);
        Assert.Contains(MercadoPagoSamples.OrderReference, note, StringComparison.Ordinal);
        Assert.Contains("declined", note, StringComparison.Ordinal);
    }

    /// <summary>
    /// A payment approved on one poll and charged back on the next is reversed, even when the checkout page has
    /// expired: Mercado Pago itself says the money was taken back, and the host reopens the invoice only on this answer.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_ForAPaymentChargedBackAfterItWasApproved_IsNoLongerPaid()
    {
        var harness = new GatewayHarness()
            .Payments(MercadoPagoSamples.Payment())
            .Payments(MercadoPagoSamples.Payment("charged_back"))
            .Preferences(MercadoPagoSamples.PreferenceEntry(MercadoPagoSamples.PastExpiry));

        var first = await harness.Gateway.GetStatusAsync(MercadoPagoSamples.OrderReference, CancellationToken.None);
        var second = await harness.Gateway.GetStatusAsync(MercadoPagoSamples.OrderReference, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Paid, first.State);
        Assert.Equal(GatewayPaymentState.Reversed, second.State);
        Assert.Equal("charged_back", second.RawStatus);
        Assert.Null(second.TransactionId);
    }

    /// <summary>
    /// A charge-back that does not check out as the order's own payment (another reference) reverses nothing: it stays
    /// a closed attempt, so an expired page declines the order as before.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_ForAChargeBackOfAnotherOrder_IsNotReversed()
    {
        var harness = new GatewayHarness()
            .Payments(MercadoPagoSamples.Payment("charged_back", reference: "INV-OTHER"))
            .Preferences(MercadoPagoSamples.PreferenceEntry(MercadoPagoSamples.PastExpiry));

        var status = await harness.Gateway.GetStatusAsync(MercadoPagoSamples.OrderReference, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Declined, status.State);
    }

    /// <summary>
    /// A rejected latest attempt hands the host the reason in the host's fixed list, and the order stays pending while
    /// the checkout page can still be paid.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_ForARejectedAttempt_CarriesTheFailureReason()
    {
        var harness = HarnessWith(
            MercadoPagoSamples.Payment("rejected", statusDetail: "cc_rejected_insufficient_amount"));

        var status = await harness.Gateway.GetStatusAsync(MercadoPagoSamples.OrderReference, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Pending, status.State);
        Assert.Equal(PaymentFailureReason.InsufficientFunds, status.FailureReason);
    }

    /// <summary>
    /// The reason survives the decline that follows the end of the checkout page, so the payer is told why.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_ForARejectedAttemptOfAnExpiredPage_IsDeclinedWithTheReason()
    {
        var harness = new GatewayHarness()
            .Payments(MercadoPagoSamples.Payment("rejected", statusDetail: "cc_rejected_high_risk"))
            .Preferences(MercadoPagoSamples.PreferenceEntry(MercadoPagoSamples.PastExpiry));

        var status = await harness.Gateway.GetStatusAsync(MercadoPagoSamples.OrderReference, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Declined, status.State);
        Assert.Equal(PaymentFailureReason.FraudSuspected, status.FailureReason);
    }

    /// <summary>A pending payment carries no reason: nothing was refused.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_ForAPendingPayment_CarriesNoFailureReason()
    {
        var harness = HarnessWith(MercadoPagoSamples.Payment("pending", statusDetail: "pending_waiting_payment"));

        var status = await harness.Gateway.GetStatusAsync(MercadoPagoSamples.OrderReference, CancellationToken.None);

        Assert.Null(status.FailureReason);
    }

    /// <summary>An order nobody has paid yet, whose page can still be paid, is pending, not declined.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_WhenThereIsNoPaymentYet_IsPending()
    {
        var harness = HarnessWith();

        var status = await harness.Gateway.GetStatusAsync(MercadoPagoSamples.OrderReference, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Pending, status.State);
        Assert.Null(status.RawStatus);
        Assert.Empty(harness.Logger.Entries);
    }

    /// <summary>An order nobody paid, whose only checkout page has expired, is declined.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_WhenThereIsNoPaymentAndThePageHasExpired_IsDeclined()
    {
        var harness = ExpiredHarnessWith();

        var status = await harness.Gateway.GetStatusAsync(MercadoPagoSamples.OrderReference, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Declined, status.State);
        Assert.Null(status.RawStatus);
        Assert.Null(status.TransactionId);
        Assert.Contains(
            MercadoPagoSamples.OrderReference,
            harness.Logger.SingleMessage(LogLevel.Information),
            StringComparison.Ordinal);
    }

    /// <summary>
    /// One checkout page that is still payable keeps the order pending, however many others have expired.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_WhenOnePageCanStillBePaid_IsPending()
    {
        var harness = new GatewayHarness()
            .Payments()
            .Preferences(
                MercadoPagoSamples.PreferenceEntry(MercadoPagoSamples.PastExpiry),
                MercadoPagoSamples.PreferenceEntry(MercadoPagoSamples.FutureExpiry));

        var status = await harness.Gateway.GetStatusAsync(MercadoPagoSamples.OrderReference, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Pending, status.State);
    }

    /// <summary>
    /// No checkout page on record, or a page that does not expire, proves nothing, so the order stays pending.
    /// </summary>
    /// <param name="withPage">Whether Mercado Pago lists a page that never expires.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetStatusAsync_WhenNoPageIsKnownToExpire_IsPending(bool withPage)
    {
        var pages = withPage ? new[] { MercadoPagoSamples.PreferenceEntry(null) } : Array.Empty<string>();
        var harness = new GatewayHarness().Payments().Preferences(pages);

        var status = await harness.Gateway.GetStatusAsync(MercadoPagoSamples.OrderReference, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Pending, status.State);
    }

    /// <summary>
    /// A failure status is raised so the host asks again, and the kind tells a transient failure from a permanent one;
    /// none of them is read as a declined payment.
    /// </summary>
    /// <param name="code">The HTTP status.</param>
    /// <param name="kind">The name of the expected failure kind.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(500, "Unavailable")]
    [InlineData(503, "Unavailable")]
    [InlineData(429, "RateLimited")]
    [InlineData(401, "Unauthorized")]
    [InlineData(403, "Unauthorized")]
    [InlineData(404, "Rejected")]
    [InlineData(400, "Rejected")]
    public async Task GetStatusAsync_RaisesAFailureStatus_NeverDeclines(int code, string kind)
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get,
            MercadoPagoSamples.SearchPath,
            (HttpStatusCode)code,
            MercadoPagoSamples.Error("not_found"));

        var ex = await Assert.ThrowsAsync<MercadoPagoApiException>(
            () => harness.Gateway.GetStatusAsync(MercadoPagoSamples.OrderReference, CancellationToken.None));

        Assert.Equal(Enum.Parse<MercadoPagoFailureKind>(kind), ex.Kind);
        Assert.Equal((HttpStatusCode)code, ex.HttpStatus);
        var warning = harness.Logger.SingleMessage(LogLevel.Warning);
        Assert.Contains($"search payments answered HTTP {code} not_found", warning, StringComparison.Ordinal);
    }

    /// <summary>
    /// A broken connection is a transport failure that is raised, and its own text is repeated nowhere: not in the
    /// message, not in the full exception text, not in an inner exception, not in the warning, which names the type.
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
        Assert.Null(ex.InnerException);
        Assert.DoesNotContain("secret detail", ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("secret detail", ex.ToString(), StringComparison.Ordinal);
        var warning = harness.Logger.SingleMessage(LogLevel.Warning);
        Assert.Contains(
            "search payments could not reach Mercado Pago",
            warning,
            StringComparison.Ordinal);
        Assert.DoesNotContain("secret detail", warning, StringComparison.Ordinal);
    }

    /// <summary>A timeout the caller did not ask for is a transport failure that is raised and logged.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_RaisesATimeoutAsATransportFailure()
    {
        var harness = new GatewayHarness();
        harness.Handler.Fail(HttpMethod.Get, MercadoPagoSamples.SearchPath, new TaskCanceledException());

        var ex = await Assert.ThrowsAsync<MercadoPagoApiException>(
            () => harness.Gateway.GetStatusAsync(MercadoPagoSamples.OrderReference, CancellationToken.None));

        Assert.Equal(MercadoPagoFailureKind.Transport, ex.Kind);
        Assert.Null(ex.InnerException);
        Assert.Contains(
            "search payments timed out",
            harness.Logger.SingleMessage(LogLevel.Warning),
            StringComparison.Ordinal);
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

        Assert.Equal(MercadoPagoFailureKind.IncompleteList, ex.Kind);
    }

    /// <summary>A search that does not say how many payments it holds cannot prove a payment and is raised.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_RaisesWhenTheSearchStatesNoTotal()
    {
        var harness = new GatewayHarness();
        var body = "{\"results\":[" + MercadoPagoSamples.Payment() + "]}";
        harness.Handler.Reply(HttpMethod.Get, MercadoPagoSamples.SearchPath, HttpStatusCode.OK, body);

        var ex = await Assert.ThrowsAsync<MercadoPagoApiException>(
            () => harness.Gateway.GetStatusAsync(MercadoPagoSamples.OrderReference, CancellationToken.None));

        Assert.Equal(MercadoPagoFailureKind.IncompleteList, ex.Kind);
    }

    /// <summary>
    /// A preference search that is incomplete, or fails, is raised: an order is never declined on a list that may miss
    /// a payable page.
    /// </summary>
    /// <param name="body">The body of the preference search answer.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("{\"total\":2,\"elements\":[]}")]
    [InlineData("{\"paging\":{\"total\":0},\"elements\":[]}")]
    [InlineData("{\"elements\":[]}")]
    public async Task GetStatusAsync_RaisesWhenThePreferenceSearchIsIncomplete(string body)
    {
        var harness = new GatewayHarness().Payments();
        harness.Handler.Reply(HttpMethod.Get, MercadoPagoSamples.PreferenceSearchPath, HttpStatusCode.OK, body);

        var ex = await Assert.ThrowsAsync<MercadoPagoApiException>(
            () => harness.Gateway.GetStatusAsync(MercadoPagoSamples.OrderReference, CancellationToken.None));

        Assert.Equal(MercadoPagoFailureKind.IncompleteList, ex.Kind);
    }

    /// <summary>A failed preference search is raised, never read as an expired page.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_RaisesWhenThePreferenceSearchFails()
    {
        var harness = new GatewayHarness().Payments();
        harness.Handler.Reply(
            HttpMethod.Get,
            MercadoPagoSamples.PreferenceSearchPath,
            HttpStatusCode.ServiceUnavailable,
            MercadoPagoSamples.Error("unavailable"));

        var ex = await Assert.ThrowsAsync<MercadoPagoApiException>(
            () => harness.Gateway.GetStatusAsync(MercadoPagoSamples.OrderReference, CancellationToken.None));

        Assert.Equal(MercadoPagoFailureKind.Unavailable, ex.Kind);
    }

    /// <summary>
    /// A search that never answers is raised as a transport failure once the clock the gateway hands its client has
    /// moved past the timeout, and is never read as a declined payment.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_RaisesASearchThatNeverAnswers_AfterTheTimeoutOnTheGatewayClock()
    {
        var harness = new GatewayHarness();
        harness.Handler.Hang(HttpMethod.Get, MercadoPagoSamples.SearchPath);
        var call = harness.Gateway.GetStatusAsync(MercadoPagoSamples.OrderReference, CancellationToken.None);
        await harness.Handler.Hanging;

        harness.Clock.Advance(TimeSpan.FromSeconds(31));

        var ex = await Assert.ThrowsAsync<MercadoPagoApiException>(() => call);
        Assert.Equal(MercadoPagoFailureKind.Transport, ex.Kind);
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
        Assert.Null(ex.InnerException);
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
