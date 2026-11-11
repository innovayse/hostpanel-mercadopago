using Innovayse.Hostpanel.Plugins.MercadoPago.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Domain;

/// <summary>A refund as the plugin understands it, free of any wire format.</summary>
/// <param name="Id">The refund id; the reference this plugin hands back to the host.</param>
/// <param name="State">The status word read once into this plugin's enum.</param>
/// <param name="Amount">
/// The amount refunded in the main unit of the payment's currency, or <see langword="null"/> when it could not be read
/// as a number.
/// </param>
internal sealed record MercadoPagoRefund(string? Id, MercadoPagoRefundStatus State, decimal? Amount)
{
    /// <summary>
    /// Tells whether the refund moves, or has moved, money back to the payer. A rejected, cancelled or unknown refund
    /// has not moved any.
    /// </summary>
    /// <returns><see langword="true"/> for an approved refund or one that is being processed.</returns>
    public bool IsAccepted()
    {
        return State is MercadoPagoRefundStatus.Approved or MercadoPagoRefundStatus.InProcess;
    }

    /// <summary>Tells whether this is an accepted refund of exactly an amount.</summary>
    /// <param name="amountMinor">The amount in minor units.</param>
    /// <param name="currency">The currency of the payment the refund belongs to.</param>
    /// <returns><see langword="true"/> when the refund is accepted and its amount equals the amount exactly.</returns>
    public bool IsAcceptedOf(long amountMinor, MercadoPagoCurrency currency)
    {
        return IsAccepted() && MercadoPagoAmounts.ToMinor(Amount, currency) == amountMinor;
    }
}
