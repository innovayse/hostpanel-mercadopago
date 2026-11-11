using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.MercadoPago.Domain;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Application;

/// <summary>
/// What the payments of an order say: the status the host gets, the proof of payment, and whether a paid answer was
/// distrusted.
/// </summary>
/// <param name="Status">The status handed to the host.</param>
/// <param name="Settlement">
/// The proof that the order took money, or <see langword="null"/> when there is none. A refund rests on it.
/// </param>
/// <param name="PaidAnswerUnusable">
/// <see langword="true"/> when Mercado Pago calls a payment paid but the answer does not check out, so it was not
/// trusted and the status is pending.
/// </param>
internal sealed record MercadoPagoStatusReading(
    GatewayPaymentStatus Status,
    MercadoPagoSettlement? Settlement,
    bool PaidAnswerUnusable);
