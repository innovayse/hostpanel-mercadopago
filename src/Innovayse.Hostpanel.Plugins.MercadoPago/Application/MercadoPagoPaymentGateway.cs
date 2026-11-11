using Hostpanel.Sdk.Base;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.MercadoPago.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.MercadoPago.Domain;
using Innovayse.Hostpanel.Plugins.MercadoPago.Domain.Enums;
using Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure;
using Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure.Exceptions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Application;

/// <summary>
/// Mercado Pago payment gateway plugin (Checkout Pro). A payment is a checkout preference whose hosted page the payer
/// completes on Mercado Pago; the gateway order id is the external reference the plugin gave the preference, which is
/// the order number. The plugin searches the payments of that reference when the host asks for the status, and refunds
/// a payment on request. It has no webhook: settlement is the host's polling of <see cref="GetStatusAsync"/>, which
/// always reads Mercado Pago's own state. It never reports a payment as declined, because the payer may pay again on
/// the same checkout page. Configured from the admin Integrations page through the <c>integration:mercadopago:*</c>
/// settings.
/// </summary>
public sealed class MercadoPagoPaymentGateway : PaymentGatewayBase, IPaymentPlugin
{
    /// <summary>The plugin id as declared in plugin.json.</summary>
    public const string PluginId = "mercadopago";

    /// <summary>The currency used until an administrator picks another.</summary>
    private const string DefaultCurrency = "ARS";

    /// <summary>The <c>mode</c> setting value that selects the access token of a test user.</summary>
    private const string TestModeName = "test";

    /// <summary>The <c>mode</c> setting value that selects the production access token.</summary>
    private const string LiveModeName = "live";

    /// <summary>Structured logger, also passed through to the API client.</summary>
    private readonly ILogger<MercadoPagoPaymentGateway> _logger;

    /// <summary>HTTP client used for every call to Mercado Pago.</summary>
    private readonly HttpClient _http;

    /// <summary>Initializes the gateway; called by the plugin activator through its public constructor.</summary>
    /// <param name="configuration">Composed configuration carrying the integration settings.</param>
    /// <param name="logger">Structured logger.</param>
    /// <param name="httpClientFactory">Factory for the outbound HTTP client.</param>
    public MercadoPagoPaymentGateway(
        IConfiguration configuration,
        ILogger<MercadoPagoPaymentGateway> logger,
        IHttpClientFactory httpClientFactory)
        : this(configuration, logger, httpClientFactory.CreateClient(PluginId))
    {
    }

    /// <summary>
    /// Test seam: initializes the gateway with an explicit HTTP client. Internal on purpose, so the activator only ever
    /// sees the factory constructor (a bare <see cref="HttpClient"/> is not registered for injection).
    /// </summary>
    /// <param name="configuration">Composed configuration carrying the integration settings.</param>
    /// <param name="logger">Structured logger.</param>
    /// <param name="httpClient">HTTP client used for Mercado Pago calls.</param>
    internal MercadoPagoPaymentGateway(
        IConfiguration configuration,
        ILogger<MercadoPagoPaymentGateway> logger,
        HttpClient httpClient)
        : base(PluginId, configuration, logger)
    {
        _logger = logger;
        _http = httpClient;
    }

    /// <inheritdoc/>
    public string CurrencyCode => ConfiguredCurrency().Numeric;

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">
    /// The order number is blank, or the return URL is not an absolute https address.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">The amount is not above zero.</exception>
    /// <exception cref="InvalidOperationException">A setting of the mode is missing or not understood.</exception>
    /// <exception cref="MercadoPagoApiException">
    /// Mercado Pago refused the call, could not be reached, or named a checkout page that is not its own.
    /// </exception>
    public async Task<PaymentSession> CreatePaymentAsync(PaymentInstruction instruction, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(instruction);
        ArgumentException.ThrowIfNullOrWhiteSpace(instruction.OrderNumber);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(instruction.AmountMinor);

        // https only: the payer is sent back to this address, so it must not travel in clear.
        if (!Uri.TryCreate(instruction.ReturnUrl, UriKind.Absolute, out var returnUri)
            || returnUri.Scheme != Uri.UriSchemeHttps)
        {
            throw new ArgumentException("The return URL must be an absolute https address.", nameof(instruction));
        }

        var client = CreateClient(ConfiguredMode());
        var preference = await client.CreatePreferenceAsync(instruction, ConfiguredCurrency(), ct);

        // The payer is sent to whatever address Mercado Pago names, so only a Mercado Pago address reaches the host.
        if (string.IsNullOrEmpty(preference.Id) || !MercadoPagoHosts.IsCheckoutUrl(preference.CheckoutUrl))
        {
            throw new MercadoPagoApiException(
                MercadoPagoOperations.CreatePreference, MercadoPagoFailureKind.UnexpectedAnswer);
        }

        return new PaymentSession(instruction.OrderNumber, preference.CheckoutUrl);
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">A setting of the mode is missing or not understood.</exception>
    /// <exception cref="MercadoPagoApiException">
    /// Mercado Pago refused the call, could not be reached, or holds more payments than one page.
    /// </exception>
    public async Task<GatewayPaymentStatus> GetStatusAsync(string gatewayOrderId, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gatewayOrderId);

        var mode = ConfiguredMode();
        var payments = await CreateClient(mode).FindPaymentsAsync(gatewayOrderId, ct);
        var reading = MercadoPagoPaymentStatusMapper.Map(payments, gatewayOrderId, mode);
        if (reading.PaidAnswerUnusable)
        {
            _logger.LogWarning(
                "Mercado Pago reports a payment for order {OrderReference} as taken, but the answer does not check out "
                + "(its reference, mode, currency or amount, or the number of payments), so it is kept pending",
                gatewayOrderId);
        }

        return reading.Status;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// This overload carries no refund id, so every call gets a fresh idempotency key and the refunded total is not
    /// consulted: two refunds of the same amount are both legitimate. The host calls
    /// <see cref="RefundAsync(RefundInstruction, CancellationToken)"/> instead.
    /// </remarks>
    public async Task<string> RefundAsync(string gatewayOrderId, long amountMinor, CancellationToken ct)
    {
        return await RefundCoreAsync(gatewayOrderId, amountMinor, null, 0, ct);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The host's <see cref="RefundInstruction.RefundId"/> is the base of the idempotency key of the refund. As Mercado
    /// Pago forgets a key after a while, the refunded total of the payment is read first: when it already covers
    /// <see cref="RefundInstruction.AlreadyRefundedMinor"/> plus the amount, the refund happened earlier and nothing is
    /// sent. A total that cannot be read exactly throws and nothing is sent.
    /// </remarks>
    public async Task<string> RefundAsync(RefundInstruction instruction, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(instruction);

        // A blank id would protect nothing, so it is refused before any call.
        ArgumentException.ThrowIfNullOrWhiteSpace(instruction.RefundId);
        ArgumentOutOfRangeException.ThrowIfNegative(instruction.AlreadyRefundedMinor);
        return await RefundCoreAsync(
            instruction.GatewayOrderId,
            instruction.AmountMinor,
            instruction.RefundId,
            instruction.AlreadyRefundedMinor,
            ct);
    }

    /// <summary>Refunds a paid order.</summary>
    /// <param name="gatewayOrderId">The order reference, the gateway order id of this plugin.</param>
    /// <param name="amountMinor">The amount in minor units.</param>
    /// <param name="hostRefundId">
    /// The host's stable refund id, or <see langword="null"/> when the caller has none.
    /// </param>
    /// <param name="alreadyRefundedMinor">
    /// What the host recorded as refunded before this refund; ignored without a refund id.
    /// </param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// The Mercado Pago refund id, or the payment id when the refund was found to have happened already.
    /// </returns>
    /// <exception cref="ArgumentException"><paramref name="gatewayOrderId"/> is blank.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="amountMinor"/> is not above zero.</exception>
    /// <exception cref="InvalidOperationException">
    /// The order is not proven paid, or the refunded total of its payment cannot be read.
    /// </exception>
    /// <exception cref="MercadoPagoApiException">
    /// Mercado Pago refused a call or could not be reached, or the refund did not happen.
    /// </exception>
    private async Task<string> RefundCoreAsync(
        string gatewayOrderId, long amountMinor, string? hostRefundId, long alreadyRefundedMinor, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gatewayOrderId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(amountMinor);

        var mode = ConfiguredMode();
        var client = CreateClient(mode);
        var payments = await client.FindPaymentsAsync(gatewayOrderId, ct);
        var settlement = MercadoPagoPaymentStatusMapper.Map(payments, gatewayOrderId, mode).Settlement
            ?? throw new InvalidOperationException(
                "Mercado Pago: the order is not proven paid, so it cannot be refunded.");

        if (hostRefundId is not null)
        {
            var refundedMinor = settlement.RefundedMinor ?? throw new InvalidOperationException(
                "Mercado Pago: the refunded total of the payment cannot be read, so the refund is not sent.");

            // Both figures are not negative, so the subtraction cannot overflow.
            if (refundedMinor - alreadyRefundedMinor >= amountMinor)
            {
                _logger.LogInformation(
                    "Mercado Pago refund {RefundId} of payment {PaymentId} skipped: {RefundedMinor} refunded covers "
                    + "{AlreadyRefundedMinor} before plus {AmountMinor}",
                    hostRefundId,
                    settlement.PaymentId,
                    refundedMinor,
                    alreadyRefundedMinor,
                    amountMinor);
                return settlement.PaymentId;
            }
        }

        var key = hostRefundId is null
            ? MercadoPagoRequestIds.ForRefund()
            : MercadoPagoRequestIds.ForRefund(settlement.PaymentId, hostRefundId, amountMinor);
        var refund = await client.CreateRefundAsync(settlement.PaymentId, settlement.Currency, amountMinor, key, ct);
        if (string.IsNullOrEmpty(refund.Id) || !refund.IsAccepted())
        {
            _logger.LogWarning(
                "Mercado Pago refund of payment {PaymentId} ended with status {Status}",
                settlement.PaymentId,
                refund.Kind);
            throw new MercadoPagoApiException(MercadoPagoOperations.CreateRefund, MercadoPagoFailureKind.RefundNotDone);
        }

        return refund.Id;
    }

    /// <summary>
    /// Gets the low-level client for the access token of a mode. It holds no state beyond the token, so it is built per
    /// call and a changed setting takes effect at once. This is the only place a client is built, and it refuses before
    /// any call when the credentials of the two modes cannot be told apart.
    /// </summary>
    /// <param name="mode">The mode whose access token authorises the calls.</param>
    /// <returns>A configured <see cref="IMercadoPagoApi"/>.</returns>
    /// <exception cref="InvalidOperationException">
    /// The token of the mode is missing, is not of a kind the mode accepts, or is the same as the token of the other
    /// mode.
    /// </exception>
    private IMercadoPagoApi CreateClient(MercadoPagoMode mode)
    {
        var settingKey = AccessTokenSetting(mode);
        var token = ConfiguredAccessToken(mode)
            ?? throw new InvalidOperationException($"Mercado Pago: '{settingKey}' setting is required.");

        // A production token in test mode, test credentials in live mode, or one token in both settings is refused
        // before any call; the message names the setting, never the token.
        if (!MercadoPagoAccessTokens.Suits(mode, token))
        {
            throw new InvalidOperationException(
                $"Mercado Pago: the '{settingKey}' setting does not suit the '{MercadoPagoConfigKeys.Mode}' setting "
                + $"({ModeName(mode)}): a production token starts with "
                + $"{MercadoPagoAccessTokens.ProductionPrefix} and test credentials with "
                + $"{MercadoPagoAccessTokens.TestPrefix}.");
        }

        var other = ConfiguredAccessToken(mode == MercadoPagoMode.Test ? MercadoPagoMode.Live : MercadoPagoMode.Test);
        if (string.Equals(token, other, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"Mercado Pago: the '{MercadoPagoConfigKeys.TestAccessToken}' "
                + $"and '{MercadoPagoConfigKeys.LiveAccessToken}' settings hold the same token, "
                + "so test and live cannot be told apart.");
        }

        return new MercadoPagoApiClient(_http, token, _logger);
    }

    /// <summary>Reads the access token of a mode, without the spaces a pasted token often carries.</summary>
    /// <param name="mode">The mode.</param>
    /// <returns>The trimmed token, or <see langword="null"/> when the setting is empty.</returns>
    private string? ConfiguredAccessToken(MercadoPagoMode mode)
    {
        var value = GetConfig(AccessTokenSetting(mode))?.Trim();
        return string.IsNullOrEmpty(value) ? null : value;
    }

    /// <summary>Gets the setting key that holds the access token of a mode.</summary>
    /// <param name="mode">The mode.</param>
    /// <returns>The setting key.</returns>
    private static string AccessTokenSetting(MercadoPagoMode mode)
    {
        return mode == MercadoPagoMode.Test
            ? MercadoPagoConfigKeys.TestAccessToken
            : MercadoPagoConfigKeys.LiveAccessToken;
    }

    /// <summary>Gets the name of a mode as the <c>mode</c> setting writes it.</summary>
    /// <param name="mode">The mode.</param>
    /// <returns>The name.</returns>
    private static string ModeName(MercadoPagoMode mode)
    {
        return mode == MercadoPagoMode.Test ? TestModeName : LiveModeName;
    }

    /// <summary>
    /// Reads the <c>mode</c> setting; an empty one means test, so a half-configured plugin moves no real money.
    /// </summary>
    /// <returns>The mode.</returns>
    /// <exception cref="InvalidOperationException">
    /// The setting holds something other than <c>test</c> or <c>live</c>.
    /// </exception>
    private MercadoPagoMode ConfiguredMode()
    {
        var raw = GetConfig(MercadoPagoConfigKeys.Mode)?.Trim();
        if (string.IsNullOrEmpty(raw))
        {
            return MercadoPagoMode.Test;
        }

        return raw.ToLowerInvariant() switch
        {
            TestModeName => MercadoPagoMode.Test,
            LiveModeName => MercadoPagoMode.Live,
            _ => throw new InvalidOperationException(
                $"Mercado Pago: the '{MercadoPagoConfigKeys.Mode}' setting must be '{TestModeName}' "
                + $"or '{LiveModeName}'."),
        };
    }

    /// <summary>Reads the <c>currency</c> setting, defaulting to Argentine pesos.</summary>
    /// <returns>The currency.</returns>
    /// <exception cref="InvalidOperationException">
    /// The setting names a currency this plugin does not charge in.
    /// </exception>
    private MercadoPagoCurrency ConfiguredCurrency()
    {
        var raw = GetConfig(MercadoPagoConfigKeys.Currency);
        var alpha = string.IsNullOrWhiteSpace(raw) ? DefaultCurrency : raw.Trim();
        return MercadoPagoCurrencies.FromAlpha(alpha)
            ?? throw new InvalidOperationException(
                $"Mercado Pago: '{alpha}' is not a currency this plugin charges in.");
    }
}
