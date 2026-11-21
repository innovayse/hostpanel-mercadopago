using Hostpanel.Sdk.Plugins.Endpoints;
using Hostpanel.Sdk.Plugins.Host;
using Innovayse.Hostpanel.Plugins.MercadoPago.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.MercadoPago.Domain;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Application;

/// <summary>
/// Answers a Mercado Pago payment notification. The signature is checked first, with the secret of the application, and
/// a notification without a valid one is refused before anything else is read. A valid notification settles nothing: it
/// names a payment, the plugin reads that payment from Mercado Pago to learn which order it belongs to, and asks the host
/// to read that order again through the status read, which stays the only way an order becomes paid. The host may ignore
/// the request, and the plugin works without it.
/// </summary>
internal sealed class MercadoPagoWebhookHandler
{
    /// <summary>The media type of the empty answers.</summary>
    private const string TextContentType = "text/plain; charset=utf-8";

    /// <summary>The status of an accepted notification, which stops Mercado Pago from sending it again.</summary>
    private const int OkStatus = 200;

    /// <summary>
    /// The status that refuses a caller. The host answers 401 itself, so a refusal by the plugin is 403, as the SDK asks.
    /// </summary>
    private const int ForbiddenStatus = 403;

    /// <summary>The secret that signs the notifications, or <see langword="null"/> when none is saved.</summary>
    private readonly string? _secret;

    /// <summary>Builds the client that reads a payment; called only after the signature checked out.</summary>
    private readonly Func<IMercadoPagoApi> _clientFactory;

    /// <summary>Structured logger; it never receives a header, a signature or the secret.</summary>
    private readonly ILogger _logger;

    /// <summary>Initializes the handler.</summary>
    /// <param name="secret">The secret that signs the notifications, or <see langword="null"/> when none is saved.</param>
    /// <param name="clientFactory">Builds the client that reads a payment; called only for a valid notification.</param>
    /// <param name="logger">Structured logger.</param>
    public MercadoPagoWebhookHandler(string? secret, Func<IMercadoPagoApi> clientFactory, ILogger logger)
    {
        _secret = secret;
        _clientFactory = clientFactory;
        _logger = logger;
    }

    /// <summary>Handles one notification.</summary>
    /// <param name="call">The matched callback call.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// A <c>403</c> for a notification whose signature does not check out, otherwise an empty <c>200</c> whether the
    /// notification was acted on or ignored.
    /// </returns>
    /// <remarks>
    /// When Mercado Pago refuses the payment read or cannot be reached, the call fails and Mercado Pago sends the
    /// notification again.
    /// </remarks>
    public async Task<PluginReply> HandleAsync(PluginCall call, CancellationToken ct)
    {
        var dataId = FirstOf(call.Query, MercadoPagoWebhook.DataIdQuery);
        if (!MercadoPagoWebhookSignature.IsValid(
                _secret,
                FirstOf(call.Headers, MercadoPagoWebhook.SignatureHeader),
                FirstOf(call.Headers, MercadoPagoWebhook.RequestIdHeader),
                dataId))
        {
            _logger.LogWarning("A Mercado Pago notification was refused: its signature does not check out");
            return Reply(ForbiddenStatus);
        }

        if (string.IsNullOrWhiteSpace(dataId)
            || FirstOf(call.Query, MercadoPagoWebhook.TypeQuery) != MercadoPagoWebhook.PaymentType)
        {
            return Reply(OkStatus);
        }

        var payment = await _clientFactory().GetPaymentAsync(dataId, ct);
        if (!string.IsNullOrWhiteSpace(payment.ExternalReference) && call.Host is IPluginHostPaymentApi host)
        {
            await host.RequestOrderReadAsync(payment.ExternalReference, ct);
            _logger.LogInformation(
                "Mercado Pago notified a payment of order {OrderReference}; the host was asked to read it",
                payment.ExternalReference);
        }

        return Reply(OkStatus);
    }

    /// <summary>Takes the first value of a header or query parameter.</summary>
    /// <param name="values">The values by name.</param>
    /// <param name="name">The name.</param>
    /// <returns>The first value, or <see langword="null"/> when there is none.</returns>
    private static string? FirstOf(IReadOnlyDictionary<string, IReadOnlyList<string>> values, string name)
    {
        return values.TryGetValue(name, out var found) ? found.FirstOrDefault() : null;
    }

    /// <summary>Builds the empty plain text answer.</summary>
    /// <param name="status">The HTTP status.</param>
    /// <returns>The reply.</returns>
    private static PluginReply Reply(int status)
    {
        return PluginReply.Raw(status, ReadOnlyMemory<byte>.Empty, TextContentType);
    }
}
