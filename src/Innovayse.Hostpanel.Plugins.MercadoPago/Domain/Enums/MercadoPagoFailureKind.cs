namespace Innovayse.Hostpanel.Plugins.MercadoPago.Domain.Enums;

/// <summary>
/// Why a call to Mercado Pago failed, so a caller can tell a refusal that will not change from an outage that may pass,
/// an unusable answer and a refund that did not happen. Every kind is a failure to raise: none of them is ever read as
/// a declined payment. Values are explicit and start at 1.
/// </summary>
internal enum MercadoPagoFailureKind
{
    /// <summary>The call got no usable response: a timeout or a broken connection. Transient.</summary>
    Transport = 1,

    /// <summary>Mercado Pago refused the access token (HTTP 401 or 403). Permanent until the setting changes.</summary>
    Unauthorized = 2,

    /// <summary>Mercado Pago asked the caller to slow down (HTTP 429). Transient.</summary>
    RateLimited = 3,

    /// <summary>Mercado Pago failed on its side (HTTP 5xx). Transient.</summary>
    Unavailable = 4,

    /// <summary>
    /// Mercado Pago refused the request for any other failure status (for example 400 or 404). Permanent: the same
    /// request would be refused again.
    /// </summary>
    Rejected = 5,

    /// <summary>
    /// Mercado Pago answered with success, but the answer is not the one the call promises: it is not the JSON
    /// expected, it is longer than the plugin reads, it lists an empty entry, it lacks a field the plugin needs, it
    /// names a checkout address that is not Mercado Pago's own, or it was served from an address that is not the API
    /// host.
    /// </summary>
    UnexpectedAnswer = 6,

    /// <summary>
    /// A search holds more results than one page, or does not say how many it holds, so it is incomplete and cannot
    /// prove that a payment or a checkout page is missing.
    /// </summary>
    IncompleteList = 7,

    /// <summary>
    /// Mercado Pago accepted the refund call, but the refund it created is rejected, cancelled or in a state this
    /// plugin does not know, so no money goes back.
    /// </summary>
    RefundNotDone = 8,

    /// <summary>
    /// A refund happened earlier, but exactly one accepted refund of the asked amount could not be found among the
    /// refunds of the payment, so its id cannot be answered.
    /// </summary>
    RefundUnidentified = 9,
}
