using Innovayse.Hostpanel.Plugins.MercadoPago.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Domain;

/// <summary>A payment as the plugin understands it, free of any wire format.</summary>
/// <param name="Id">The Mercado Pago payment id, or <see langword="null"/> when it could not be read.</param>
/// <param name="Status">The status word exactly as Mercado Pago wrote it, for example <c>approved</c>.</param>
/// <param name="ExternalReference">The reference the plugin gave the order, which ties the payment to it.</param>
/// <param name="CurrencyCode">The alphabetic currency code of the payment, when Mercado Pago stated it.</param>
/// <param name="Amount">
/// The amount of the payment in the main unit of its currency, or <see langword="null"/> when it could not be read as a
/// number.
/// </param>
/// <param name="RefundedAmount">
/// The total refunded so far, in the main unit, or <see langword="null"/> when it could not be read as a number.
/// </param>
/// <param name="LiveMode">
/// <see langword="true"/> for a payment of production credentials, <see langword="false"/> for a test one,
/// <see langword="null"/> when Mercado Pago did not say.
/// </param>
internal sealed record MercadoPagoPayment(
    string? Id,
    string? Status,
    string? ExternalReference,
    string? CurrencyCode,
    decimal? Amount,
    decimal? RefundedAmount,
    bool? LiveMode)
{
    /// <summary>
    /// Gets the status as this plugin's enum; a word it does not know is
    /// <see cref="MercadoPagoPaymentStatus.Unknown"/>.
    /// </summary>
    public MercadoPagoPaymentStatus Kind => MercadoPagoWire.Parse(Status, MercadoPagoPaymentStatus.Unknown);
}
