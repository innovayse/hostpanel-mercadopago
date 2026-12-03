using Innovayse.Hostpanel.Plugins.MercadoPago.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Domain;

/// <summary>A payment as the plugin understands it, free of any wire format.</summary>
/// <param name="Id">The Mercado Pago payment id, or <see langword="null"/> when it could not be read.</param>
/// <param name="Status">
/// The status word as Mercado Pago wrote it, for example <c>approved</c>, when it is a short identifier (see
/// <see cref="MercadoPagoText.AsIdentifier"/>), otherwise <see langword="null"/>: it reaches the host as a diagnostic
/// and a log line, so it is bounded.
/// </param>
/// <param name="State">The status word read once into this plugin's enum.</param>
/// <param name="ExternalReference">The reference the plugin gave the order, which ties the payment to it.</param>
/// <param name="CurrencyCode">The alphabetic currency code of the payment, when Mercado Pago stated it.</param>
/// <param name="Amount">
/// The amount of the payment in the main unit of its currency, or <see langword="null"/> when Mercado Pago wrote it in
/// a form that is not a decimal number.
/// </param>
/// <param name="RefundedAmount">
/// The total refunded so far, in the main unit, or <see langword="null"/> when it could not be read as a number.
/// </param>
/// <param name="LiveMode">
/// <see langword="true"/> for a payment of production credentials, <see langword="false"/> for a test one,
/// <see langword="null"/> when Mercado Pago did not say.
/// </param>
/// <param name="StatusDetail">
/// The documented reason behind the status (for example <c>cc_rejected_insufficient_amount</c>) when it is a short
/// identifier (see <see cref="MercadoPagoText.AsIdentifier"/>), otherwise <see langword="null"/>. It is read only to
/// tell the host why a payment was refused (see <see cref="MercadoPagoFailureReasons"/>) and is never logged.
/// </param>
internal sealed record MercadoPagoPayment(
    string? Id,
    string? Status,
    MercadoPagoPaymentStatus State,
    string? ExternalReference,
    string? CurrencyCode,
    decimal? Amount,
    decimal? RefundedAmount,
    bool? LiveMode,
    string? StatusDetail = null)
{
    /// <summary>
    /// Tells whether the payer can no longer pay through this attempt: it was rejected, cancelled or charged back. Any
    /// other state, one this plugin does not know included, may still end in money, so it is not closed.
    /// </summary>
    /// <returns><see langword="true"/> for a rejected, cancelled or charged back payment.</returns>
    public bool IsClosed()
    {
        return State is MercadoPagoPaymentStatus.Rejected
            or MercadoPagoPaymentStatus.Cancelled
            or MercadoPagoPaymentStatus.ChargedBack;
    }
}
