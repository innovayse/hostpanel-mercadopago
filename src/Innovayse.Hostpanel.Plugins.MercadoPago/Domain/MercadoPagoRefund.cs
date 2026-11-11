using Innovayse.Hostpanel.Plugins.MercadoPago.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Domain;

/// <summary>A refund as the plugin understands it, free of any wire format.</summary>
/// <param name="Id">The refund id; the reference this plugin hands back to the host.</param>
/// <param name="Status">The status word exactly as Mercado Pago wrote it, for example <c>approved</c>.</param>
internal sealed record MercadoPagoRefund(string? Id, string? Status)
{
    /// <summary>
    /// Gets the status as this plugin's enum; a word it does not know is <see cref="MercadoPagoRefundStatus.Unknown"/>.
    /// </summary>
    public MercadoPagoRefundStatus Kind => MercadoPagoWire.Parse(Status, MercadoPagoRefundStatus.Unknown);

    /// <summary>
    /// Tells whether the refund moves, or has moved, money back to the payer. A rejected, cancelled or unknown one has
    /// not.
    /// </summary>
    /// <returns><see langword="true"/> for an approved refund or one that is being processed.</returns>
    public bool IsAccepted()
    {
        return Kind is MercadoPagoRefundStatus.Approved or MercadoPagoRefundStatus.InProcess;
    }
}
