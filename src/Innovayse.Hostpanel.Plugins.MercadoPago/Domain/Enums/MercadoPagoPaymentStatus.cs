namespace Innovayse.Hostpanel.Plugins.MercadoPago.Domain.Enums;

/// <summary>
/// The status of a Mercado Pago payment (<c>pending</c>, <c>approved</c>, <c>authorized</c>, <c>in_process</c>,
/// <c>in_mediation</c>, <c>rejected</c>, <c>cancelled</c>, <c>refunded</c>, <c>charged_back</c>). Read with
/// <see cref="MercadoPagoStatusWords.ReadPayment"/>. Values start at 1.
/// </summary>
internal enum MercadoPagoPaymentStatus
{
    /// <summary>A status this plugin does not know; treated as not finished.</summary>
    Unknown = 1,

    /// <summary>The payer has not completed the payment yet.</summary>
    Pending = 2,

    /// <summary>The payment was approved and credited to the merchant.</summary>
    Approved = 3,

    /// <summary>The payment was authorised but not captured yet.</summary>
    Authorized = 4,

    /// <summary>The payment is being reviewed.</summary>
    InProcess = 5,

    /// <summary>The payer opened a dispute.</summary>
    InMediation = 6,

    /// <summary>The payment was rejected; the payer may try again on the same checkout page.</summary>
    Rejected = 7,

    /// <summary>The payment was cancelled or expired; the payer may try again on the same checkout page.</summary>
    Cancelled = 8,

    /// <summary>The payment was refunded in full.</summary>
    Refunded = 9,

    /// <summary>The payer disputed the payment with the card issuer and the amount was taken back.</summary>
    ChargedBack = 10,
}
