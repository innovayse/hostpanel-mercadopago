using Innovayse.Hostpanel.Plugins.MercadoPago.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Domain;

/// <summary>
/// The proof that an order took money. It exists only when the payment is the order's own (its external reference
/// equals the id the host asked about), belongs to the credentials of the configured mode, is approved or refunded,
/// carries a known currency and a positive amount that is exactly a whole number of minor units. A status read and a
/// refund both rest on it, so the two can never disagree about what counts as paid.
/// </summary>
/// <param name="PaymentId">The Mercado Pago payment id that took the money.</param>
/// <param name="RawStatus">The payment status word as Mercado Pago wrote it.</param>
/// <param name="Currency">The currency of the payment.</param>
/// <param name="AmountMinor">The amount Mercado Pago took, in minor units; above zero.</param>
/// <param name="RefundedMinor">
/// The total refunded so far, or <see langword="null"/> when Mercado Pago's figure cannot be read exactly.
/// </param>
/// <param name="IsRefunded">
/// <see langword="true"/> when the whole payment was refunded, so it no longer holds the money.
/// </param>
internal sealed record MercadoPagoSettlement(
    string PaymentId,
    string? RawStatus,
    MercadoPagoCurrency Currency,
    long AmountMinor,
    long? RefundedMinor,
    bool IsRefunded)
{
    /// <summary>Tells whether a payment took money, which is the first condition of a settlement.</summary>
    /// <param name="payment">The payment.</param>
    /// <returns><see langword="true"/> for an approved payment or one that was refunded in full.</returns>
    public static bool TookMoney(MercadoPagoPayment payment)
    {
        return payment.State is MercadoPagoPaymentStatus.Approved or MercadoPagoPaymentStatus.Refunded;
    }

    /// <summary>Builds the proof from a payment that took money.</summary>
    /// <param name="payment">The payment as Mercado Pago reports it.</param>
    /// <param name="requestedId">The order reference the host asked about.</param>
    /// <param name="mode">
    /// The configured mode, which decides whether the payment must be a production or a test one.
    /// </param>
    /// <returns>The proof, or <see langword="null"/> when any condition is not met.</returns>
    public static MercadoPagoSettlement? TryCreate(MercadoPagoPayment payment, string requestedId, MercadoPagoMode mode)
    {
        if (!TookMoney(payment)
            || payment.Id is not { Length: > 0 } paymentId
            || !string.Equals(payment.ExternalReference, requestedId, StringComparison.Ordinal)
            || payment.LiveMode != (mode == MercadoPagoMode.Live)
            || MercadoPagoCurrencies.FromVendor(payment.CurrencyCode) is not { } currency)
        {
            return null;
        }

        if (MercadoPagoAmounts.ToMinor(payment.Amount, currency) is not { } amountMinor || amountMinor <= 0)
        {
            return null;
        }

        return new MercadoPagoSettlement(
            paymentId,
            payment.Status,
            currency,
            amountMinor,
            MercadoPagoAmounts.ToMinor(payment.RefundedAmount, currency),
            payment.State == MercadoPagoPaymentStatus.Refunded);
    }
}
