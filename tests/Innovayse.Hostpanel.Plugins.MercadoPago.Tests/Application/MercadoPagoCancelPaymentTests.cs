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
/// Cancelling an unpaid order: its open checkout pages are ended early, and nothing is ended once money has moved or
/// may still move.
/// </summary>
public sealed class MercadoPagoCancelPaymentTests
{
    /// <summary>A checkout page with an expiry that has not come, and a page that is gone, as the search lists them.</summary>
    private static readonly string[] OpenAndGone =
    [
        MercadoPagoSamples.PreferenceEntry(MercadoPagoSamples.FutureExpiry),
        MercadoPagoSamples.PreferenceEntry(MercadoPagoSamples.PastExpiry),
    ];

    /// <summary>Sets up the fake to accept the end of the sample preference.</summary>
    /// <param name="harness">The harness.</param>
    private static void EndAccepted(GatewayHarness harness)
    {
        harness.Handler.Reply(
            HttpMethod.Put,
            MercadoPagoSamples.PreferenceOfPath,
            HttpStatusCode.OK,
            MercadoPagoSamples.Preference());
    }

    /// <summary>The gateway is a cancel plugin, so the host asks it to cancel.</summary>
    [Fact]
    public void Gateway_IsACancelPlugin()
    {
        Assert.IsAssignableFrom<IPaymentCancelPlugin>(new GatewayHarness().Gateway);
    }

    /// <summary>
    /// An order nobody paid has its open checkout page ended at the moment of the call and its expired page left alone,
    /// and the outcome is cancelled.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CancelPaymentAsync_WhenNobodyPaid_EndsTheOpenPagesOnly()
    {
        var harness = new GatewayHarness().Payments().Preferences(OpenAndGone);
        EndAccepted(harness);

        var result = await harness.Gateway.CancelPaymentAsync(
            MercadoPagoSamples.OrderReference, CancellationToken.None);

        Assert.Equal(PaymentCancelOutcome.Cancelled, result.Outcome);
        Assert.Null(result.GatewayReference);
        var put = Assert.Single(harness.Handler.Requests, request => request.Method == HttpMethod.Put);
        Assert.Equal(MercadoPagoSamples.PreferenceOfPath, put.Path);
        Assert.Equal(GatewayHarness.TestAuthorization, put.Headers["Authorization"]);
        using var body = JsonDocument.Parse(put.Body);
        Assert.True(body.RootElement.GetProperty("expires").GetBoolean());
        Assert.Equal("2026-11-12T10:00:00.000+00:00", body.RootElement.GetProperty("expiration_date_to").GetString());
        Assert.Contains(
            MercadoPagoSamples.OrderReference,
            harness.Logger.SingleMessage(LogLevel.Information),
            StringComparison.Ordinal);
    }

    /// <summary>A failed attempt does not stop the order from being cancelled: nothing can still end in money.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CancelPaymentAsync_AfterAFailedAttempt_Cancels()
    {
        var harness = new GatewayHarness()
            .Payments(MercadoPagoSamples.Payment("rejected"))
            .Preferences(MercadoPagoSamples.PreferenceEntry(MercadoPagoSamples.FutureExpiry));
        EndAccepted(harness);

        var result = await harness.Gateway.CancelPaymentAsync(
            MercadoPagoSamples.OrderReference, CancellationToken.None);

        Assert.Equal(PaymentCancelOutcome.Cancelled, result.Outcome);
    }

    /// <summary>
    /// A payment that took money, or one that may still end in money, makes the order not cancellable, and no page is
    /// touched.
    /// </summary>
    /// <param name="status">The status of the payment.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("approved")]
    [InlineData("in_process")]
    [InlineData("pending")]
    [InlineData("authorized")]
    public async Task CancelPaymentAsync_WhenAPaymentTookOrMayTakeMoney_IsNotCancellable(string status)
    {
        var harness = new GatewayHarness()
            .Payments(MercadoPagoSamples.Payment(status))
            .Preferences(MercadoPagoSamples.PreferenceEntry(MercadoPagoSamples.FutureExpiry));

        var result = await harness.Gateway.CancelPaymentAsync(
            MercadoPagoSamples.OrderReference, CancellationToken.None);

        Assert.Equal(PaymentCancelOutcome.NotCancellable, result.Outcome);
        Assert.DoesNotContain(harness.Handler.Requests, request => request.Method == HttpMethod.Put);
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Get, MercadoPagoSamples.PreferenceSearchPath));
    }

    /// <summary>
    /// An order with no checkout page on record is not cancellable, because nothing proves the payer cannot pay.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CancelPaymentAsync_WhenNoPageIsOnRecord_IsNotCancellable()
    {
        var harness = new GatewayHarness().Payments().Preferences();

        var result = await harness.Gateway.CancelPaymentAsync(
            MercadoPagoSamples.OrderReference, CancellationToken.None);

        Assert.Equal(PaymentCancelOutcome.NotCancellable, result.Outcome);
        Assert.DoesNotContain(harness.Handler.Requests, request => request.Method == HttpMethod.Put);
    }

    /// <summary>
    /// An order whose pages are all past their expiry is already cancelled, even a page that expired a minute ago and is
    /// still inside the grace period of a status read, and nothing is sent.
    /// </summary>
    /// <param name="expiry">The expiry of the only page.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(MercadoPagoSamples.PastExpiry)]
    [InlineData(MercadoPagoSamples.JustExpired)]
    public async Task CancelPaymentAsync_WhenEveryPageHasExpired_IsAlreadyCancelled(string expiry)
    {
        var harness = new GatewayHarness().Payments().Preferences(MercadoPagoSamples.PreferenceEntry(expiry));

        var result = await harness.Gateway.CancelPaymentAsync(
            MercadoPagoSamples.OrderReference, CancellationToken.None);

        Assert.Equal(PaymentCancelOutcome.AlreadyCancelled, result.Outcome);
        Assert.DoesNotContain(harness.Handler.Requests, request => request.Method == HttpMethod.Put);
    }

    /// <summary>A refusal of the end of a page is raised, never reported as a cancelled order.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CancelPaymentAsync_WhenMercadoPagoRefusesTheEnd_Raises()
    {
        var harness = new GatewayHarness()
            .Payments()
            .Preferences(MercadoPagoSamples.PreferenceEntry(MercadoPagoSamples.FutureExpiry));
        harness.Handler.Reply(
            HttpMethod.Put,
            MercadoPagoSamples.PreferenceOfPath,
            HttpStatusCode.BadRequest,
            MercadoPagoSamples.Error());

        var ex = await Assert.ThrowsAsync<MercadoPagoApiException>(
            () => harness.Gateway.CancelPaymentAsync(MercadoPagoSamples.OrderReference, CancellationToken.None));

        Assert.Equal(MercadoPagoFailureKind.Rejected, ex.Kind);
        Assert.DoesNotContain("secret detail", ex.Message, StringComparison.Ordinal);
    }

    /// <summary>A page the search lists without an id cannot be ended, which is raised and not skipped.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CancelPaymentAsync_WhenAPageHasNoId_Raises()
    {
        var harness = new GatewayHarness()
            .Payments()
            .Preferences("{\"expires\":true,\"expiration_date_to\":\"" + MercadoPagoSamples.FutureExpiry + "\"}");

        var ex = await Assert.ThrowsAsync<MercadoPagoApiException>(
            () => harness.Gateway.CancelPaymentAsync(MercadoPagoSamples.OrderReference, CancellationToken.None));

        Assert.Equal(MercadoPagoFailureKind.UnexpectedAnswer, ex.Kind);
    }

    /// <summary>A blank order id is refused before any call, and so is a missing token.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CancelPaymentAsync_WithABlankOrderOrNoToken_RefusesBeforeAnyCall()
    {
        var harness = new GatewayHarness();
        var noToken = GatewayHarness.With(MercadoPagoConfigKeys.TestAccessToken, null);

        await Assert.ThrowsAsync<ArgumentException>(
            () => harness.Gateway.CancelPaymentAsync(" ", CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => noToken.Gateway.CancelPaymentAsync(MercadoPagoSamples.OrderReference, CancellationToken.None));

        Assert.Empty(harness.Handler.Requests);
        Assert.Empty(noToken.Handler.Requests);
    }
}
