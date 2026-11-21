using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.MercadoPago.Domain;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Application.Interfaces;

/// <summary>
/// The calls this plugin makes to Mercado Pago. The application layer depends on this port, never on the HTTP client
/// behind it, so the details of the vendor's HTTP API stay in the infrastructure layer.
/// </summary>
internal interface IMercadoPagoApi
{
    /// <summary>Reads the account the access token of this client belongs to.</summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The account.</returns>
    Task<MercadoPagoAccount> ReadAccountAsync(CancellationToken ct);

    /// <summary>
    /// Creates a checkout preference for one amount that stops being payable after a fixed time. Mercado Pago answers
    /// with the preference id and the hosted checkout page to send the payer to.
    /// </summary>
    /// <param name="instruction">The payment to start; its order number becomes the external reference.</param>
    /// <param name="currency">The currency to charge in.</param>
    /// <param name="createdAt">The moment the preference is created, from which its lifetime runs.</param>
    /// <param name="checkout">The merchant's checkout settings: its lifetime and the choices for the page.</param>
    /// <param name="notificationUrl">
    /// The https address Mercado Pago sends notifications about the payment to, or <see langword="null"/> to ask for none.
    /// </param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The created preference.</returns>
    Task<MercadoPagoPreference> CreatePreferenceAsync(
        PaymentInstruction instruction,
        MercadoPagoCurrency currency,
        DateTimeOffset createdAt,
        MercadoPagoCheckoutSettings checkout,
        string? notificationUrl,
        CancellationToken ct);

    /// <summary>
    /// Ends a checkout preference early by moving its expiry to the given moment, so the payer can no longer pay on its
    /// page.
    /// </summary>
    /// <param name="preferenceId">The id of the preference.</param>
    /// <param name="endsAt">The moment the preference stops being payable.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when Mercado Pago has accepted the new expiry.</returns>
    Task EndPreferenceAsync(string preferenceId, DateTimeOffset endsAt, CancellationToken ct);

    /// <summary>Lists the checkout preferences made for an order, from the one page the search returns.</summary>
    /// <param name="externalReference">The reference the plugin gave the order when it created the preference.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The preferences; empty when none is found.</returns>
    Task<IReadOnlyList<MercadoPagoPreference>> FindPreferencesAsync(string externalReference, CancellationToken ct);

    /// <summary>Lists the payments made for an order, newest first, from the one page the search returns.</summary>
    /// <param name="externalReference">The reference the plugin gave the order when it created the preference.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The payments; empty when the payer has not paid yet.</returns>
    Task<IReadOnlyList<MercadoPagoPayment>> FindPaymentsAsync(string externalReference, CancellationToken ct);

    /// <summary>Reads one payment by its Mercado Pago id.</summary>
    /// <param name="paymentId">The Mercado Pago payment id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The payment.</returns>
    Task<MercadoPagoPayment> GetPaymentAsync(string paymentId, CancellationToken ct);

    /// <summary>Lists the refunds already made against a payment.</summary>
    /// <param name="paymentId">The Mercado Pago payment id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The refunds, each with its id, status and amount.</returns>
    Task<IReadOnlyList<MercadoPagoRefund>> FindRefundsAsync(string paymentId, CancellationToken ct);

    /// <summary>Refunds part of a payment.</summary>
    /// <param name="paymentId">The Mercado Pago payment id.</param>
    /// <param name="currency">The currency of the payment.</param>
    /// <param name="amountMinor">The amount to refund, in minor units.</param>
    /// <param name="idempotencyKey">
    /// The idempotency key of this refund; a repeat under the same key returns the first.
    /// </param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The refund.</returns>
    Task<MercadoPagoRefund> CreateRefundAsync(
        string paymentId,
        MercadoPagoCurrency currency,
        long amountMinor,
        string idempotencyKey,
        CancellationToken ct);
}
