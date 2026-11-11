using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.MercadoPago.Domain;
using Innovayse.Hostpanel.Plugins.MercadoPago.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Application;

/// <summary>
/// Turns the payments Mercado Pago holds for an order into the status the host understands. Every status handed to the
/// host is built here.
/// </summary>
internal static class MercadoPagoPaymentStatusMapper
{
    /// <summary>
    /// Reads the payments of an order. The order is paid only when exactly one payment took money and
    /// <see cref="MercadoPagoSettlement.TryCreate"/> accepts it: it is the order's own, of the configured mode, in a
    /// known currency with a positive amount that reads exactly. Any other answer for a payment that took money (two
    /// such payments, a payment that does not check out) is pending and flagged, so a half-readable answer never pays
    /// an invoice. A payment that was refunded in full is pending too: it no longer holds the money. Every other
    /// status, rejected and cancelled ones included, is pending, because the payer may try again on the same checkout
    /// page; the plugin never reports a payment as declined.
    /// </summary>
    /// <param name="payments">The payments of the order, newest first.</param>
    /// <param name="requestedId">The order reference the host asked about.</param>
    /// <param name="mode">The configured mode.</param>
    /// <returns>
    /// The status for the host, the proof of payment when there is one, and whether a paid answer was distrusted.
    /// </returns>
    public static MercadoPagoStatusReading Map(
        IReadOnlyList<MercadoPagoPayment> payments, string requestedId, MercadoPagoMode mode)
    {
        var tookMoney = payments.Where(MercadoPagoSettlement.TookMoney).ToList();
        if (tookMoney.Count == 0)
        {
            return new MercadoPagoStatusReading(Pending(payments.FirstOrDefault()?.Status), null, false);
        }

        var settlement = tookMoney.Count == 1 ? MercadoPagoSettlement.TryCreate(tookMoney[0], requestedId, mode) : null;
        if (settlement is null)
        {
            return new MercadoPagoStatusReading(Pending(tookMoney[0].Status), null, true);
        }

        if (settlement.IsRefunded)
        {
            return new MercadoPagoStatusReading(Pending(settlement.RawStatus), settlement, false);
        }

        var paid = new GatewayPaymentStatus(
            GatewayPaymentState.Paid,
            settlement.PaymentId,
            settlement.RawStatus,
            settlement.AmountMinor,
            settlement.Currency.Numeric);
        return new MercadoPagoStatusReading(paid, settlement, false);
    }

    /// <summary>Builds a pending status that hands the host no transaction id and no amount.</summary>
    /// <param name="rawStatus">The raw status for diagnostics, or <see langword="null"/> when there is none.</param>
    /// <returns>The pending status.</returns>
    private static GatewayPaymentStatus Pending(string? rawStatus)
    {
        return new GatewayPaymentStatus(GatewayPaymentState.Pending, null, rawStatus);
    }
}
