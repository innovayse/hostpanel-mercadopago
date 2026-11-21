using System.Net;
using Hostpanel.Sdk.Plugins.Endpoints;
using Hostpanel.Sdk.Plugins.Enums;
using Innovayse.Hostpanel.Plugins.MercadoPago.Domain.Enums;
using Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure.Exceptions;
using Innovayse.Hostpanel.Plugins.MercadoPago.Tests.Support;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Tests.Application;

/// <summary>
/// The payment webhook: a notification without a valid signature is refused before anything else, and a valid one only
/// makes the plugin ask the host to read the order again.
/// </summary>
public sealed class MercadoPagoWebhookTests
{
    /// <summary>Builds a gateway with the webhook secret saved and the payment read answered.</summary>
    /// <returns>The harness.</returns>
    private static GatewayHarness Harness()
    {
        return GatewayHarness
            .With(MercadoPagoConfigKeys.WebhookSecret, WebhookCalls.Secret)
            .PaymentRead(MercadoPagoSamples.Payment());
    }

    /// <summary>Checks the reply is an empty plain text answer with the given status.</summary>
    /// <param name="reply">The reply.</param>
    /// <param name="status">The expected status.</param>
    private static void AssertEmpty(PluginReply reply, int status)
    {
        Assert.Equal(PluginReplyKind.Raw, reply.Kind);
        Assert.Equal(status, reply.Status);
        Assert.True(reply.RawBody.IsEmpty);
        Assert.StartsWith("text/plain", reply.ContentType, StringComparison.Ordinal);
    }

    /// <summary>
    /// A valid payment notification reads that payment once and asks the host to read the order it names, and settles
    /// nothing itself.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_ValidPaymentNotification_ReadsThePaymentAndRequestsOneRead()
    {
        var harness = Harness();
        var host = new RecordingPaymentHostApi();

        var reply = await harness.Gateway.HandleAsync(WebhookCalls.Signed(host), CancellationToken.None);

        AssertEmpty(reply, 200);
        Assert.Equal(new[] { MercadoPagoSamples.OrderReference }, host.Requested.ToArray());
        var read = Assert.Single(harness.Handler.Requests);
        Assert.Equal(MercadoPagoSamples.PaymentPath, read.Path);
        Assert.Equal(GatewayHarness.TestAuthorization, read.Headers["Authorization"]);
        Assert.DoesNotContain(WebhookCalls.Secret, harness.Logger.SingleMessage(LogLevel.Information), StringComparison.Ordinal);
    }

    /// <summary>
    /// A notification with a wrong, missing or tampered signature is refused with a 403, nothing is read from Mercado
    /// Pago and the host is not asked for anything.
    /// </summary>
    /// <param name="scenario">The name of the scenario.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("wrong secret")]
    [InlineData("no signature")]
    [InlineData("tampered id")]
    [InlineData("no request id header")]
    public async Task HandleAsync_InvalidSignature_IsRefusedAndNothingIsRead(string scenario)
    {
        var harness = Harness();
        var host = new RecordingPaymentHostApi();
        var signed = WebhookCalls.SignatureHeader(WebhookCalls.Secret, MercadoPagoSamples.PaymentId, WebhookCalls.RequestId);
        var call = scenario switch
        {
            "wrong secret" => WebhookCalls.Call(
                host,
                MercadoPagoSamples.PaymentId,
                "payment",
                WebhookCalls.SignatureHeader("other", MercadoPagoSamples.PaymentId, WebhookCalls.RequestId),
                WebhookCalls.RequestId),
            "no signature" => WebhookCalls.Call(host, MercadoPagoSamples.PaymentId, "payment", null, WebhookCalls.RequestId),
            "tampered id" => WebhookCalls.Call(host, "999", "payment", signed, WebhookCalls.RequestId),
            "no request id header" => WebhookCalls.Call(host, MercadoPagoSamples.PaymentId, "payment", signed, null),
            _ => throw new ArgumentOutOfRangeException(nameof(scenario), scenario, "Not a scenario of this test."),
        };

        var reply = await harness.Gateway.HandleAsync(call, CancellationToken.None);

        AssertEmpty(reply, 403);
        Assert.Empty(harness.Handler.Requests);
        Assert.Empty(host.Requested);
        Assert.Single(harness.Logger.Entries, entry => entry.Level == LogLevel.Warning);
    }

    /// <summary>With no secret saved nothing can be verified, so even a call signed with an empty key is refused.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_WithoutASavedSecret_IsRefused()
    {
        var harness = new GatewayHarness().PaymentRead(MercadoPagoSamples.Payment());
        var host = new RecordingPaymentHostApi();
        var call = WebhookCalls.Call(
            host,
            MercadoPagoSamples.PaymentId,
            "payment",
            WebhookCalls.SignatureHeader(string.Empty, MercadoPagoSamples.PaymentId, WebhookCalls.RequestId),
            WebhookCalls.RequestId);

        var reply = await harness.Gateway.HandleAsync(call, CancellationToken.None);

        AssertEmpty(reply, 403);
        Assert.Empty(harness.Handler.Requests);
        Assert.Empty(host.Requested);
    }

    /// <summary>A refusal does not depend on the other settings: a bad mode never decides how an unsigned call ends.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_UnsignedCall_IsRefusedEvenWithABadMode()
    {
        var harness = GatewayHarness.With(
            (MercadoPagoConfigKeys.WebhookSecret, WebhookCalls.Secret),
            (MercadoPagoConfigKeys.Mode, "nonsense"));

        var reply = await harness.Gateway.HandleAsync(
            WebhookCalls.Call(new RecordingPaymentHostApi(), MercadoPagoSamples.PaymentId, "payment", null, null),
            CancellationToken.None);

        AssertEmpty(reply, 403);
    }

    /// <summary>A valid notification of another type is answered and ignored, with no call to Mercado Pago.</summary>
    /// <param name="type">The type of the notification, or <see langword="null"/> for none.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("merchant_order")]
    [InlineData("subscription_preapproval")]
    [InlineData(null)]
    public async Task HandleAsync_NotificationOfAnotherType_IsAnsweredAndIgnored(string? type)
    {
        var harness = Harness();
        var host = new RecordingPaymentHostApi();
        var call = WebhookCalls.Call(
            host,
            MercadoPagoSamples.PaymentId,
            type,
            WebhookCalls.SignatureHeader(WebhookCalls.Secret, MercadoPagoSamples.PaymentId, WebhookCalls.RequestId),
            WebhookCalls.RequestId);

        var reply = await harness.Gateway.HandleAsync(call, CancellationToken.None);

        AssertEmpty(reply, 200);
        Assert.Empty(harness.Handler.Requests);
        Assert.Empty(host.Requested);
    }

    /// <summary>A valid notification without a payment id is answered and ignored.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_NotificationWithoutAPaymentId_IsAnsweredAndIgnored()
    {
        var harness = Harness();
        var host = new RecordingPaymentHostApi();
        var call = WebhookCalls.Call(
            host,
            null,
            "payment",
            WebhookCalls.SignatureHeader(WebhookCalls.Secret, null, WebhookCalls.RequestId),
            WebhookCalls.RequestId);

        var reply = await harness.Gateway.HandleAsync(call, CancellationToken.None);

        AssertEmpty(reply, 200);
        Assert.Empty(harness.Handler.Requests);
        Assert.Empty(host.Requested);
    }

    /// <summary>A host without the payment capability cannot take a read request, and the call is still answered.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_HostWithoutThePaymentCapability_IsAnswered()
    {
        var harness = Harness();

        var reply = await harness.Gateway.HandleAsync(WebhookCalls.Signed(new PlainHostApi()), CancellationToken.None);

        AssertEmpty(reply, 200);
    }

    /// <summary>A payment that carries no order reference requests nothing.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_PaymentWithoutAReference_RequestsNothing()
    {
        var harness = GatewayHarness
            .With(MercadoPagoConfigKeys.WebhookSecret, WebhookCalls.Secret)
            .PaymentRead("{\"id\":1234567890,\"status\":\"approved\"}");
        var host = new RecordingPaymentHostApi();

        var reply = await harness.Gateway.HandleAsync(WebhookCalls.Signed(host), CancellationToken.None);

        AssertEmpty(reply, 200);
        Assert.Empty(host.Requested);
    }

    /// <summary>
    /// A payment Mercado Pago cannot give is raised, so the call fails and Mercado Pago sends the notification again;
    /// the host is not asked for anything.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_WhenThePaymentCannotBeRead_Raises()
    {
        var harness = GatewayHarness.With(MercadoPagoConfigKeys.WebhookSecret, WebhookCalls.Secret);
        harness.Handler.Reply(
            HttpMethod.Get,
            MercadoPagoSamples.PaymentPath,
            HttpStatusCode.NotFound,
            MercadoPagoSamples.Error());
        var host = new RecordingPaymentHostApi();

        var ex = await Assert.ThrowsAsync<MercadoPagoApiException>(
            () => harness.Gateway.HandleAsync(WebhookCalls.Signed(host), CancellationToken.None));

        Assert.Equal(MercadoPagoFailureKind.Rejected, ex.Kind);
        Assert.Empty(host.Requested);
    }

    /// <summary>A missing call is refused.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_NullCall_IsRefused()
    {
        var harness = new GatewayHarness();

        await Assert.ThrowsAsync<ArgumentNullException>(() => harness.Gateway.HandleAsync(null!, CancellationToken.None));
    }
}
