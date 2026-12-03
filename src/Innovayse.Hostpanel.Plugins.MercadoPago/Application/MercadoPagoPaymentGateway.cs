using Hostpanel.Sdk.Base;
using Hostpanel.Sdk.Plugins.Endpoints;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Http;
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
/// the order number. The plugin searches the payments of that reference when the host asks for the status, refunds
/// a payment on request, and cancels an unpaid order by ending its checkout pages early. Settlement stays the host's
/// polling of <see cref="GetStatusAsync"/>, which always reads Mercado Pago's own state; the signed payment webhook only
/// asks the host to poll sooner (see <see cref="MercadoPagoWebhookHandler"/>) and never marks anything paid. The
/// checkout page expires after the lifetime the merchant set (seven days by default), and the plugin reports an order
/// as declined only when its payment was refunded in full or when every checkout page of the order has expired (past
/// the merchant's grace period, see <see cref="MercadoPagoPreference.HasExpired"/>) and no payment is left that could
/// still end in money; while the payer can still pay it stays pending. Configured from the admin Integrations page
/// through the <c>integration:mercadopago:*</c> settings, which <see cref="MercadoPagoSettingsReader"/> reads and
/// checks.
/// </summary>
public sealed class MercadoPagoPaymentGateway : PaymentGatewayBase, IPaymentCancelPlugin, IPaymentRefundStatePlugin, IPluginEndpoints
{
    /// <summary>The plugin id as declared in plugin.json.</summary>
    public const string PluginId = "mercadopago";

    /// <summary>Structured logger, also passed through to the API client.</summary>
    private readonly ILogger<MercadoPagoPaymentGateway> _logger;

    /// <summary>HTTP client used for every call to Mercado Pago.</summary>
    private readonly HttpClient _http;

    /// <summary>The clock that dates a new preference and tells whether a checkout page has expired.</summary>
    private readonly TimeProvider _time;

    /// <summary>Sends the calls to Mercado Pago with a deadline and reads their answers with a limit.</summary>
    private readonly PluginHttp _pluginHttp;

    /// <summary>Reads and checks the plugin's settings.</summary>
    private readonly MercadoPagoSettingsReader _settings;

    /// <summary>Initializes the gateway; called by the plugin activator through its public constructor.</summary>
    /// <param name="configuration">Composed configuration carrying the integration settings.</param>
    /// <param name="logger">Structured logger.</param>
    /// <param name="httpClientFactory">Factory for the outbound HTTP client.</param>
    public MercadoPagoPaymentGateway(
        IConfiguration configuration,
        ILogger<MercadoPagoPaymentGateway> logger,
        IHttpClientFactory httpClientFactory)
        : this(configuration, logger, httpClientFactory.CreateClient(PluginId), TimeProvider.System)
    {
    }

    /// <summary>
    /// Test seam: initializes the gateway with an explicit HTTP client and clock. Internal on purpose, so the activator
    /// only ever sees the factory constructor (a bare <see cref="HttpClient"/> is not registered for injection).
    /// </summary>
    /// <param name="configuration">Composed configuration carrying the integration settings.</param>
    /// <param name="logger">Structured logger.</param>
    /// <param name="httpClient">HTTP client used for Mercado Pago calls.</param>
    /// <param name="time">The clock.</param>
    internal MercadoPagoPaymentGateway(
        IConfiguration configuration,
        ILogger<MercadoPagoPaymentGateway> logger,
        HttpClient httpClient,
        TimeProvider time)
        : base(PluginId, configuration, logger)
    {
        _logger = logger;
        _http = httpClient;
        _time = time;
        _pluginHttp = new PluginHttp(time);
        _settings = new MercadoPagoSettingsReader(GetConfig);
    }

    /// <inheritdoc/>
    public string CurrencyCode => _settings.Currency().Numeric;

    /// <inheritdoc/>
    /// <remarks>
    /// <see cref="PaymentInstruction.Language"/> and <see cref="PaymentInstruction.CustomerRef"/> are deliberately not
    /// read: Checkout Pro picks the page language from the payer, and the customer reference belongs to saved payment
    /// methods, which this plugin does not offer. What the host knows of the payer is sent to prefill the page (see
    /// <see cref="MercadoPagoPayer"/>), the invoice lines become the items when they add up to the amount (see
    /// <see cref="MercadoPagoItems"/>), and the due date can end the page (see
    /// <see cref="MercadoPagoCheckoutSettings.ExpiryOf"/>). Notifications are asked for only when the host gave its
    /// callback address and the webhook secret is saved; a payment is never refused for lack of either.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// The order number is blank, or the return URL is not an absolute https address.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">The amount is not above zero.</exception>
    /// <exception cref="InvalidOperationException">
    /// A setting is missing or not understood, or the account of a production-looking token does not suit the mode (not
    /// a test user in the test mode, a test user in the live mode).
    /// </exception>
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

        var mode = _settings.Mode();
        var token = _settings.AccessToken(mode);
        var currency = _settings.Currency();
        var checkout = _settings.Checkout();
        var client = BuildClient(token);
        await EnsureAccountSuitsModeAsync(client, mode, token, ct);

        var preference = await client.CreatePreferenceAsync(
            instruction, currency, _time.GetUtcNow(), checkout, NotificationUrlOf(instruction), ct);

        // The payer is sent to whatever address Mercado Pago names, so only a Mercado Pago address reaches the host.
        if (string.IsNullOrEmpty(preference.Id) || !MercadoPagoHosts.IsCheckoutUrl(preference.CheckoutUrl))
        {
            throw new MercadoPagoApiException(
                MercadoPagoOperations.CreatePreference,
                MercadoPagoFailureKind.UnexpectedAnswer);
        }

        return new PaymentSession(instruction.OrderNumber, preference.CheckoutUrl);
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">A setting of the mode is missing or not understood.</exception>
    /// <exception cref="MercadoPagoApiException">
    /// Mercado Pago refused the call, could not be reached, or holds more payments or checkout pages than one page.
    /// </exception>
    public async Task<GatewayPaymentStatus> GetStatusAsync(string gatewayOrderId, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gatewayOrderId);

        var mode = _settings.Mode();
        var client = CreateClient(mode);
        var payments = await client.FindPaymentsAsync(gatewayOrderId, ct);
        var reading = MercadoPagoPaymentStatusMapper.Map(payments, gatewayOrderId, mode);
        if (reading.PaidAnswerUnusable)
        {
            _logger.LogWarning(
                "Mercado Pago reports a payment for order {OrderReference} as taken, but the answer does not check out "
                + "(its reference, mode, currency or amount, or the number of payments), so it is kept pending",
                gatewayOrderId);
        }

        if (reading.AllAttemptsClosed
            && await CheckoutPagesExpiredAsync(client, gatewayOrderId, _settings.ExpiryGrace(), ct))
        {
            _logger.LogInformation(
                "Mercado Pago order {OrderReference} is declined: every checkout page expired and no payment is left "
                + "that could still end in money",
                gatewayOrderId);
            return MercadoPagoPaymentStatusMapper.Declined(reading.Status.RawStatus) with
            {
                FailureReason = reading.Status.FailureReason,
            };
        }

        return reading.Status;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// An order is cancelled by moving the expiry of its open checkout pages to now (<c>PUT /checkout/preferences/{id}</c>),
    /// which Mercado Pago has no other call for. The pages are found through the preference search by the order
    /// reference, so the gateway order id needs to carry nothing more. A payment that took money, or one that may still
    /// end in money, makes the order <see cref="PaymentCancelOutcome.NotCancellable"/>, as does an order with no page on
    /// record, because nothing then proves the payer cannot pay. An order whose pages have all expired is
    /// <see cref="PaymentCancelOutcome.AlreadyCancelled"/>. A cancelled order is read as declined by the status read once
    /// the merchant's grace period after the new expiry has passed.
    /// </remarks>
    /// <exception cref="ArgumentException"><paramref name="gatewayOrderId"/> is blank.</exception>
    /// <exception cref="InvalidOperationException">A setting of the mode is missing or not understood.</exception>
    /// <exception cref="MercadoPagoApiException">
    /// Mercado Pago refused a call, could not be reached, or named a checkout page without an id.
    /// </exception>
    public async Task<PaymentCancelResult> CancelPaymentAsync(string gatewayOrderId, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gatewayOrderId);

        var mode = _settings.Mode();
        var client = CreateClient(mode);
        var payments = await client.FindPaymentsAsync(gatewayOrderId, ct);
        if (!MercadoPagoPaymentStatusMapper.Map(payments, gatewayOrderId, mode).AllAttemptsClosed)
        {
            return new PaymentCancelResult(PaymentCancelOutcome.NotCancellable, null);
        }

        var preferences = await client.FindPreferencesAsync(gatewayOrderId, ct);
        if (preferences.Count == 0)
        {
            return new PaymentCancelResult(PaymentCancelOutcome.NotCancellable, null);
        }

        var now = _time.GetUtcNow();
        var open = preferences.Where(preference => !preference.HasExpired(now, TimeSpan.Zero)).ToList();
        if (open.Count == 0)
        {
            return new PaymentCancelResult(PaymentCancelOutcome.AlreadyCancelled, null);
        }

        foreach (var preference in open)
        {
            if (string.IsNullOrEmpty(preference.Id))
            {
                throw new MercadoPagoApiException(
                    MercadoPagoOperations.SearchPreferences,
                    MercadoPagoFailureKind.UnexpectedAnswer);
            }

            await client.EndPreferenceAsync(preference.Id, now, ct);
        }

        _logger.LogInformation(
            "Mercado Pago order {OrderReference} is cancelled: {Count} open checkout pages were ended",
            gatewayOrderId,
            open.Count);
        return new PaymentCancelResult(PaymentCancelOutcome.Cancelled, null);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The one route the plugin declares is Mercado Pago's payment webhook (see <see cref="MercadoPagoWebhookHandler"/>).
    /// It refuses a notification without a valid signature, settles nothing, and only asks the host to read the order
    /// again.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="call"/> is <see langword="null"/>.</exception>
    /// <exception cref="MercadoPagoApiException">
    /// Mercado Pago refused the read of the notified payment or could not be reached.
    /// </exception>
    public async Task<PluginReply> HandleAsync(PluginCall call, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(call);

        // The client is built only for a notification whose signature checked out, so a bad setting never decides how
        // an unsigned call is answered.
        var handler = new MercadoPagoWebhookHandler(
            _settings.WebhookSecret(),
            () => CreateClient(_settings.Mode()),
            _logger);
        return await handler.HandleAsync(call, ct);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The host's <see cref="RefundInstruction.RefundId"/> is the base of the idempotency key of the refund. The payment
    /// to refund is the one the host recorded as paid when <see cref="RefundInstruction.TransactionId"/> is set, read by
    /// its id, and otherwise the one payment of the order that took money, found through the payment search. Either way
    /// it must check out as the order's own payment of the configured mode. As Mercado Pago forgets a key after a while,
    /// the refunded total of the payment is read first: when it already covers
    /// <see cref="RefundInstruction.AlreadyRefundedMinor"/> plus the amount, the refund happened earlier and nothing is
    /// sent; the id of that earlier refund is read from the refunds of the payment and answered, and when exactly one
    /// accepted refund of the amount cannot be found the call throws. A total that cannot be read exactly throws and
    /// nothing is sent.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// The order id is blank, or the refund id is empty, longer than 64 characters or holds anything but visible ASCII.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The amount is not above zero, or the total the host recorded as refunded is negative.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// The order is not proven paid, or the refunded total of its payment cannot be read.
    /// </exception>
    /// <exception cref="MercadoPagoApiException">
    /// Mercado Pago refused a call or could not be reached, the refund did not happen, or the earlier refund cannot be
    /// identified among the refunds of the payment.
    /// </exception>
    public async Task<PaymentRefundResult> StartRefundAsync(RefundInstruction instruction, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(instruction);
        ArgumentException.ThrowIfNullOrWhiteSpace(instruction.GatewayOrderId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(instruction.AmountMinor);

        // An id that is not one stable token would protect nothing, so it is refused before any call.
        MercadoPagoRequestIds.EnsureRefundId(instruction.RefundId);
        ArgumentOutOfRangeException.ThrowIfNegative(instruction.AlreadyRefundedMinor);

        var mode = _settings.Mode();
        var client = CreateClient(mode);
        var settlement = await ReadSettlementAsync(client, mode, instruction, ct);
        var refundedMinor = settlement.RefundedMinor ?? throw new InvalidOperationException(
            "Mercado Pago: the refunded total of the payment cannot be read, so the refund is not sent.");

        // Both figures are not negative, so the subtraction cannot overflow.
        if (refundedMinor - instruction.AlreadyRefundedMinor >= instruction.AmountMinor)
        {
            _logger.LogInformation(
                "Mercado Pago refund {RefundId} of payment {PaymentId} skipped: {RefundedMinor} refunded covers "
                + "{AlreadyRefundedMinor} before plus {AmountMinor}",
                instruction.RefundId,
                settlement.PaymentId,
                refundedMinor,
                instruction.AlreadyRefundedMinor,
                instruction.AmountMinor);
            var earlier = await EarlierRefundAsync(client, settlement, instruction.RefundId, instruction.AmountMinor, ct);
            return ResultOf(earlier);
        }

        var key = MercadoPagoRequestIds.ForRefund(settlement.PaymentId, instruction.RefundId, instruction.AmountMinor);
        var refund = await client.CreateRefundAsync(
            settlement.PaymentId,
            settlement.Currency,
            instruction.AmountMinor,
            key,
            ct);
        if (string.IsNullOrEmpty(refund.Id) || !refund.IsAccepted())
        {
            _logger.LogWarning(
                "Mercado Pago refund of payment {PaymentId} ended with status {Status}",
                settlement.PaymentId,
                refund.State);
            throw new MercadoPagoApiException(MercadoPagoOperations.CreateRefund, MercadoPagoFailureKind.RefundNotDone);
        }

        return ResultOf(refund);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The host of 0.12.0 and later calls <see cref="StartRefundAsync"/> instead; this overload starts the same refund
    /// and answers its reference, accepted whether it is approved or still being processed.
    /// </remarks>
    /// <exception cref="ArgumentException">See <see cref="StartRefundAsync"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">See <see cref="StartRefundAsync"/>.</exception>
    /// <exception cref="InvalidOperationException">See <see cref="StartRefundAsync"/>.</exception>
    /// <exception cref="MercadoPagoApiException">See <see cref="StartRefundAsync"/>.</exception>
    public async Task<string> RefundAsync(RefundInstruction instruction, CancellationToken ct)
    {
        return (await StartRefundAsync(instruction, ct)).GatewayReference;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The refund of the host's <see cref="RefundInstruction.RefundId"/> is found among the refunds of its payment by the
    /// reference <see cref="StartRefundAsync"/> answered, and its status word is read again: <c>approved</c> is
    /// completed, <c>in_process</c> is pending, <c>rejected</c> and <c>cancelled</c> are failed. A refund that is not
    /// listed, or has a status this plugin does not know, throws, so the host asks again later instead of guessing.
    /// </remarks>
    /// <exception cref="ArgumentException">The order id or the gateway reference is blank.</exception>
    /// <exception cref="InvalidOperationException">The order is not proven paid.</exception>
    /// <exception cref="MercadoPagoApiException">
    /// Mercado Pago refused a call or could not be reached, or the refund is not listed or has no status that is known.
    /// </exception>
    public async Task<PaymentRefundResult> GetRefundStateAsync(
        RefundInstruction instruction,
        string gatewayReference,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(instruction);
        ArgumentException.ThrowIfNullOrWhiteSpace(instruction.GatewayOrderId);
        ArgumentException.ThrowIfNullOrWhiteSpace(gatewayReference);

        var mode = _settings.Mode();
        var client = CreateClient(mode);
        var settlement = await ReadSettlementAsync(client, mode, instruction, ct);
        var refunds = await client.FindRefundsAsync(settlement.PaymentId, ct);
        var refund = refunds.FirstOrDefault(r => string.Equals(r.Id, gatewayReference, StringComparison.Ordinal))
            ?? throw new MercadoPagoApiException(
                MercadoPagoOperations.ListRefunds,
                MercadoPagoFailureKind.RefundUnidentified);

        return refund.State switch
        {
            MercadoPagoRefundStatus.Approved => PaymentRefundResult.Completed(gatewayReference),
            MercadoPagoRefundStatus.InProcess => PaymentRefundResult.Pending(gatewayReference),
            MercadoPagoRefundStatus.Rejected or MercadoPagoRefundStatus.Cancelled =>
                PaymentRefundResult.Failed(gatewayReference),
            _ => throw new MercadoPagoApiException(
                MercadoPagoOperations.ListRefunds,
                MercadoPagoFailureKind.UnexpectedAnswer),
        };
    }

    /// <summary>Turns a refund Mercado Pago accepted into the result the host reads.</summary>
    /// <param name="refund">An accepted refund with an id.</param>
    /// <returns>Completed for an approved refund, pending for one that is still being processed.</returns>
    private static PaymentRefundResult ResultOf(MercadoPagoRefund refund)
    {
        var id = refund.Id ?? throw new InvalidOperationException("An accepted refund always has an id.");
        return refund.State == MercadoPagoRefundStatus.Approved
            ? PaymentRefundResult.Completed(id)
            : PaymentRefundResult.Pending(id);
    }

    /// <summary>
    /// Works out the address Mercado Pago sends notifications to. A notification could not be verified without the
    /// secret, so none is asked for until it is saved; and without the callback address of the host there is no address
    /// to give.
    /// </summary>
    /// <param name="instruction">The host's payment instruction.</param>
    /// <returns>The address, or <see langword="null"/> to ask for no notifications.</returns>
    private string? NotificationUrlOf(PaymentInstruction instruction)
    {
        return _settings.WebhookSecret() is null
            ? null
            : MercadoPagoWebhook.NotificationUrl(instruction.CallbackBaseUrl);
    }

    /// <summary>
    /// Finds the proof of payment a refund is made against. When the host handed back the transaction id it recorded,
    /// that one payment is read by its id, which leaves no doubt about which payment is meant; otherwise (a payment
    /// recorded before the host kept the id) the payments of the order are searched and exactly one of them must have
    /// taken money. Both paths end in <see cref="MercadoPagoSettlement.TryCreate"/>, so a payment is refundable only
    /// when it is the order's own, of the configured mode, in a known currency with an amount that reads exactly.
    /// </summary>
    /// <param name="client">The Mercado Pago client.</param>
    /// <param name="mode">The configured mode, which the payment must belong to.</param>
    /// <param name="instruction">The refund the host asked for.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The proof of payment.</returns>
    /// <exception cref="InvalidOperationException">The order is not proven paid.</exception>
    /// <exception cref="MercadoPagoApiException">Mercado Pago refused the call or could not be reached.</exception>
    private async Task<MercadoPagoSettlement> ReadSettlementAsync(
        IMercadoPagoApi client,
        MercadoPagoMode mode,
        RefundInstruction instruction,
        CancellationToken ct)
    {
        MercadoPagoSettlement? settlement;
        if (string.IsNullOrWhiteSpace(instruction.TransactionId))
        {
            var payments = await client.FindPaymentsAsync(instruction.GatewayOrderId, ct);
            settlement = MercadoPagoPaymentStatusMapper.Map(payments, instruction.GatewayOrderId, mode).Settlement;
        }
        else
        {
            var payment = await client.GetPaymentAsync(instruction.TransactionId, ct);
            settlement = MercadoPagoSettlement.TryCreate(payment, instruction.GatewayOrderId, mode);
        }

        return settlement ?? throw new InvalidOperationException(
            "Mercado Pago: the order is not proven paid, so it cannot be refunded.");
    }

    /// <summary>
    /// Finds the refund that already happened, among the refunds of the payment: the one accepted refund
    /// whose amount is exactly the asked one. Anything else is a guess, so none or several throw.
    /// </summary>
    /// <param name="client">The Mercado Pago client.</param>
    /// <param name="settlement">The proof of payment the refund is made against.</param>
    /// <param name="hostRefundId">The host's refund id, for the warning only.</param>
    /// <param name="amountMinor">The asked amount in minor units.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The earlier refund, which has an id.</returns>
    /// <exception cref="MercadoPagoApiException">
    /// Mercado Pago could not be asked, or does not list exactly one accepted refund of the amount.
    /// </exception>
    private async Task<MercadoPagoRefund> EarlierRefundAsync(
        IMercadoPagoApi client,
        MercadoPagoSettlement settlement,
        string hostRefundId,
        long amountMinor,
        CancellationToken ct)
    {
        var refunds = await client.FindRefundsAsync(settlement.PaymentId, ct);
        var matching = refunds.Where(r => r.IsAcceptedOf(amountMinor, settlement.Currency)).ToList();
        if (matching is not [{ Id: { Length: > 0 } }])
        {
            _logger.LogWarning(
                "Mercado Pago refund {RefundId} of payment {PaymentId} happened earlier, but {Matching} accepted "
                + "refunds of {AmountMinor} are listed, so its id cannot be answered",
                hostRefundId,
                settlement.PaymentId,
                matching.Count,
                amountMinor);
            throw new MercadoPagoApiException(
                MercadoPagoOperations.ListRefunds,
                MercadoPagoFailureKind.RefundUnidentified);
        }

        return matching[0];
    }

    /// <summary>
    /// Tells whether no checkout page of an order can be paid any more: Mercado Pago lists at least one, and every one
    /// has expired. An order with no page on record is not expired, because nothing proves the payer cannot pay.
    /// </summary>
    /// <param name="client">The Mercado Pago client.</param>
    /// <param name="orderReference">The order reference the preferences were created with.</param>
    /// <param name="grace">How long after its expiry a page still counts as payable.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns><see langword="true"/> when every checkout page of the order has expired.</returns>
    /// <exception cref="MercadoPagoApiException">
    /// Mercado Pago refused the call, could not be reached, or holds more pages than one.
    /// </exception>
    private async Task<bool> CheckoutPagesExpiredAsync(
        IMercadoPagoApi client,
        string orderReference,
        TimeSpan grace,
        CancellationToken ct)
    {
        var preferences = await client.FindPreferencesAsync(orderReference, ct);
        var now = _time.GetUtcNow();
        return preferences.Count > 0 && preferences.All(preference => preference.HasExpired(now, grace));
    }

    /// <summary>
    /// Checks that a production-looking token belongs to the kind of account the mode works with. The prefix cannot
    /// tell a production token from the access token of a test seller account, and a payment made with the wrong one
    /// would either take real money that the plugin believes is a test, or start payments that move no money in live
    /// mode. Both settings stay, with the mode, because this proof rests on the <c>test_user</c> tag of the account,
    /// which has not been confirmed against a test account (see the README), and the explicit mode is the guard that
    /// does not depend on it.
    /// </summary>
    /// <param name="client">The Mercado Pago client built with the token.</param>
    /// <param name="mode">The configured mode.</param>
    /// <param name="token">The access token; never written to a message.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the token is accepted.</returns>
    /// <exception cref="InvalidOperationException">The account of the token does not suit the mode.</exception>
    /// <exception cref="MercadoPagoApiException">Mercado Pago could not be asked who owns the token.</exception>
    private static async Task EnsureAccountSuitsModeAsync(
        IMercadoPagoApi client,
        MercadoPagoMode mode,
        string token,
        CancellationToken ct)
    {
        if (!MercadoPagoAccessTokens.NeedsAccountProof(token))
        {
            return;
        }

        var account = await client.ReadAccountAsync(ct);
        if (!account.SuitsMode(mode))
        {
            var reason = mode == MercadoPagoMode.Test
                ? "looks like a production token and its account is not a test user"
                : "belongs to a test user";
            throw new InvalidOperationException(
                $"Mercado Pago: the '{MercadoPagoSettingsReader.AccessTokenKey(mode)}' setting {reason}, "
                + "so no payment is started with it.");
        }
    }

    /// <summary>
    /// Gets the low-level client for the access token of a mode. It holds no state beyond the token, so it is built per
    /// call and a changed setting takes effect at once.
    /// </summary>
    /// <param name="mode">The mode whose access token authorises the calls.</param>
    /// <returns>A configured <see cref="IMercadoPagoApi"/>.</returns>
    /// <exception cref="InvalidOperationException">
    /// The token of the mode is missing, is not of a kind the mode accepts, or is the same as the token saved for the
    /// other mode of the plugin.
    /// </exception>
    private IMercadoPagoApi CreateClient(MercadoPagoMode mode)
    {
        return BuildClient(_settings.AccessToken(mode));
    }

    /// <summary>
    /// Builds the low-level client. This is the only place a client is built.
    /// </summary>
    /// <param name="token">The validated access token.</param>
    /// <returns>A configured <see cref="IMercadoPagoApi"/>.</returns>
    private MercadoPagoApiClient BuildClient(string token)
    {
        return new MercadoPagoApiClient(_http, token, _logger, _pluginHttp);
    }
}
