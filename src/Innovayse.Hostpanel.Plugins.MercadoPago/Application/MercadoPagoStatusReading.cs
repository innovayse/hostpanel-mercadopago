using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.MercadoPago.Domain;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Application;

/// <summary>
/// What the payments of an order say: the status the host gets, the proof of payment, whether a paid answer was
/// distrusted, and whether the payer can still pay through an attempt already made.
/// </summary>
/// <param name="Status">The status handed to the host.</param>
/// <param name="Settlement">
/// The proof that the order took money, or <see langword="null"/> when there is none. A refund rests on it.
/// </param>
/// <param name="PaidAnswerUnusable">
/// <see langword="true"/> when Mercado Pago calls a payment paid but the answer does not check out, so it was not
/// trusted and the status is pending.
/// </param>
/// <param name="AllAttemptsClosed">
/// <see langword="true"/> when no payment can still end in money: there is no payment, or every one was rejected,
/// cancelled or charged back, or refunded in full (several of them). Only then can an expired checkout page end the
/// order.
/// </param>
internal sealed record MercadoPagoStatusReading(
    GatewayPaymentStatus Status,
    MercadoPagoSettlement? Settlement,
    bool PaidAnswerUnusable,
    bool AllAttemptsClosed);
