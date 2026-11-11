namespace Innovayse.Hostpanel.Plugins.MercadoPago.Domain.Enums;

/// <summary>
/// The status of a Mercado Pago refund (<c>approved</c>, <c>in_process</c>, <c>rejected</c>, <c>cancelled</c>). Read
/// with <see cref="MercadoPagoStatusWords.ReadRefund"/>. Values start at 1.
/// </summary>
internal enum MercadoPagoRefundStatus
{
    /// <summary>A status this plugin does not know; never reported as done.</summary>
    Unknown = 1,

    /// <summary>The refund was approved and the money goes back to the payer.</summary>
    Approved = 2,

    /// <summary>The refund is being processed and the money goes back to the payer.</summary>
    InProcess = 3,

    /// <summary>The refund was rejected and no money goes back.</summary>
    Rejected = 4,

    /// <summary>The refund was cancelled and no money goes back.</summary>
    Cancelled = 5,
}
