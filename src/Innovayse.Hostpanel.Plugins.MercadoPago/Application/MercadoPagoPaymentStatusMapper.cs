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
    /// Reads the payments of an order. The order is paid when exactly one payment is approved and
    /// <see cref="MercadoPagoSettlement.TryCreate"/> accepts it: it is the order's own, of the configured mode, in a
    /// known currency with a positive amount that reads exactly. Any other answer for a payment that took money (two
    /// approved payments, a payment that does not check out) is pending and flagged, so a half-readable answer never
    /// pays an invoice. An order whose only money-taking payment was refunded in full is declined, as the host's
    /// contract says of a refunded payment; a refunded payment beside an approved one is just history; several payments
    /// all refunded in full leave the order pending until its checkout pages have expired. Every other
    /// status is pending, because the payer may try again on the same checkout page; whether that page has expired is
    /// the caller's question, asked only when <see cref="MercadoPagoStatusReading.AllAttemptsClosed"/> says no payment
    /// can still end in money.
    /// </summary>
    /// <param name="payments">The payments of the order, newest first.</param>
    /// <param name="requestedId">The order reference the host asked about.</param>
    /// <param name="mode">The configured mode.</param>
    /// <returns>
    /// The status for the host, the proof of payment when there is one, and whether a paid answer was distrusted.
    /// </returns>
    public static MercadoPagoStatusReading Map(
        IReadOnlyList<MercadoPagoPayment> payments,
        string requestedId,
        MercadoPagoMode mode)
    {
        var tookMoney = payments.Where(MercadoPagoSettlement.TookMoney).ToList();
        if (tookMoney.Count == 0)
        {
            // Mercado Pago itself says the issuer took the money back. The order is not closed for good: the host
            // reopens the invoice, so an expired checkout page must not turn this answer into a plain decline.
            if (payments
                    .Select(p => MercadoPagoSettlement.TryCreateReversed(p, requestedId, mode))
                    .OfType<MercadoPagoSettlement>()
                    .FirstOrDefault() is { } reversed)
            {
                return new MercadoPagoStatusReading(
                    new GatewayPaymentStatus(GatewayPaymentState.Reversed, null, reversed.RawStatus),
                    null,
                    false,
                    false);
            }

            var latest = payments.FirstOrDefault();
            return new MercadoPagoStatusReading(
                WithReason(Pending(latest?.Status), latest),
                null,
                false,
                payments.All(p => p.IsClosed()));
        }

        var approved = tookMoney.Where(p => p.State == MercadoPagoPaymentStatus.Approved).ToList();
        if (approved.Count > 0)
        {
            var proof = approved.Count == 1 ? MercadoPagoSettlement.TryCreate(approved[0], requestedId, mode) : null;
            if (proof is null)
            {
                return Distrusted(approved[0].Status);
            }

            // A refund needs one payment to aim at: a refunded sibling leaves the status paid but the refund open.
            return new MercadoPagoStatusReading(Paid(proof), tookMoney.Count == 1 ? proof : null, false, false);
        }

        // No payment is approved: every one that took money was refunded in full, and each must check out on its own.
        var proofs = tookMoney
            .Select(p => MercadoPagoSettlement.TryCreate(p, requestedId, mode))
            .OfType<MercadoPagoSettlement>()
            .ToList();
        if (proofs.Count != tookMoney.Count)
        {
            return Distrusted(tookMoney[0].Status);
        }

        if (proofs is [var only])
        {
            return new MercadoPagoStatusReading(Declined(only.RawStatus), only, false, false);
        }

        // Several refunded payments leave no single one to aim a refund at, and the money is back with the payer: the
        // order is over once the checkout pages are gone and no other attempt could still end in money.
        return new MercadoPagoStatusReading(
            Pending(proofs[0].RawStatus),
            null,
            false,
            payments.All(p => p.IsClosed() || p.State == MercadoPagoPaymentStatus.Refunded));
    }

    /// <summary>
    /// Builds the declined status of an order that cannot be paid any more: a payment refunded in full, or a checkout
    /// page that expired with no payment left that could end in money. It hands the host no transaction id.
    /// </summary>
    /// <param name="rawStatus">The raw status for diagnostics, or <see langword="null"/> when there is none.</param>
    /// <returns>The declined status.</returns>
    public static GatewayPaymentStatus Declined(string? rawStatus)
    {
        return new GatewayPaymentStatus(GatewayPaymentState.Declined, null, rawStatus);
    }

    /// <summary>
    /// Adds to a status the reason Mercado Pago gave for rejecting the latest attempt, so the host can tell the payer
    /// why in their own language. Only a rejected payment has one; any other latest payment leaves the status as it is.
    /// </summary>
    /// <param name="status">The status to add the reason to.</param>
    /// <param name="latest">The newest payment of the order, or <see langword="null"/> when there is none.</param>
    /// <returns>The status, with the reason when there is one.</returns>
    public static GatewayPaymentStatus WithReason(GatewayPaymentStatus status, MercadoPagoPayment? latest)
    {
        return latest is { State: MercadoPagoPaymentStatus.Rejected }
            ? status with { FailureReason = MercadoPagoFailureReasons.Of(latest.StatusDetail) }
            : status;
    }

    /// <summary>
    /// Builds the reading of a payment that took money but cannot be trusted: pending, flagged, with no proof.
    /// </summary>
    /// <param name="rawStatus">The raw status of the payment for diagnostics.</param>
    /// <returns>The reading.</returns>
    private static MercadoPagoStatusReading Distrusted(string? rawStatus)
    {
        return new MercadoPagoStatusReading(Pending(rawStatus), null, true, false);
    }

    /// <summary>Builds the paid status that hands the host the proof it compares with the invoice.</summary>
    /// <param name="proof">The proof of payment.</param>
    /// <returns>The paid status.</returns>
    private static GatewayPaymentStatus Paid(MercadoPagoSettlement proof)
    {
        return new GatewayPaymentStatus(
            GatewayPaymentState.Paid,
            proof.PaymentId,
            proof.RawStatus,
            proof.AmountMinor,
            proof.Currency.Numeric);
    }

    /// <summary>Builds a pending status that hands the host no transaction id and no amount.</summary>
    /// <param name="rawStatus">The raw status for diagnostics, or <see langword="null"/> when there is none.</param>
    /// <returns>The pending status.</returns>
    private static GatewayPaymentStatus Pending(string? rawStatus)
    {
        return new GatewayPaymentStatus(GatewayPaymentState.Pending, null, rawStatus);
    }
}
