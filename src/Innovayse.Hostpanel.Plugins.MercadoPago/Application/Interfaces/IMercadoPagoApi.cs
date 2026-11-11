using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.MercadoPago.Domain;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Application.Interfaces;

/// <summary>
/// The calls this plugin makes to Mercado Pago. The application layer depends on this port, never on the HTTP client
/// behind it.
/// </summary>
internal interface IMercadoPagoApi
{
    /// <summary>
    /// Creates a checkout preference for one amount. Mercado Pago answers with the preference id and the hosted
    /// checkout page to send the payer to.
    /// </summary>
    /// <param name="instruction">The payment to start; its order number becomes the external reference.</param>
    /// <param name="currency">The currency to charge in.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The created preference.</returns>
    Task<MercadoPagoPreference> CreatePreferenceAsync(
        PaymentInstruction instruction, MercadoPagoCurrency currency, CancellationToken ct);

    /// <summary>Lists the payments made for an order, newest first, from the one page the search returns.</summary>
    /// <param name="externalReference">The reference the plugin gave the order when it created the preference.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The payments; empty when the payer has not paid yet.</returns>
    Task<IReadOnlyList<MercadoPagoPayment>> FindPaymentsAsync(string externalReference, CancellationToken ct);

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
        string paymentId, MercadoPagoCurrency currency, long amountMinor, string idempotencyKey, CancellationToken ct);
}
