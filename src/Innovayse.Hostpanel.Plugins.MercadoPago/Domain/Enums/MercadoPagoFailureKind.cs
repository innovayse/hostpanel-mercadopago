namespace Innovayse.Hostpanel.Plugins.MercadoPago.Domain.Enums;

/// <summary>
/// Why a call to Mercado Pago failed, so a caller can tell a refusal from an outage, an unusable answer and a refund
/// that did not happen. Every kind is a failure to raise: none of them is ever read as a declined payment. Values start
/// at 1.
/// </summary>
internal enum MercadoPagoFailureKind
{
    /// <summary>The call got no usable response: a timeout or a broken connection.</summary>
    Transport = 1,

    /// <summary>Mercado Pago answered with a failure status.</summary>
    Refused = 2,

    /// <summary>
    /// Mercado Pago answered with success, but the answer is not the one the call promises: it is not the JSON
    /// expected, it lacks a field the plugin needs, or it names a checkout address that is not Mercado Pago's own.
    /// </summary>
    UnexpectedAnswer = 3,

    /// <summary>The search holds more payments than one page, so it is incomplete and cannot prove a payment.</summary>
    IncompletePaymentList = 4,

    /// <summary>
    /// Mercado Pago accepted the refund call, but the refund it created is rejected, cancelled or in a state this
    /// plugin does not know, so no money goes back.
    /// </summary>
    RefundNotDone = 5,
}
