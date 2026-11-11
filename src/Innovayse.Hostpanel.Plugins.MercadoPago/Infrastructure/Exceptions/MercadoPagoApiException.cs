using System.Net;
using Innovayse.Hostpanel.Plugins.MercadoPago.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure.Exceptions;

/// <summary>
/// A call to Mercado Pago failed: Mercado Pago refused it, answered with something unusable, did not answer, or the
/// refund it made did not happen. The message names the operation, the kind of failure, the HTTP status, Mercado Pago's
/// error code and its request id, and nothing else: no response body, no credential, no payer data and no inner
/// exception, whose text could repeat any of them. The error code and the request id are written as given, so the code
/// that builds the exception admits only a short identifier into them.
/// </summary>
internal sealed class MercadoPagoApiException : Exception
{
    /// <summary>Initializes the exception.</summary>
    /// <param name="operation">What was being done, for example <c>create preference</c>.</param>
    /// <param name="kind">Why the call failed.</param>
    /// <param name="httpStatus">The HTTP status, or <see langword="null"/> when there was no usable response.</param>
    /// <param name="errorCode">
    /// Mercado Pago's error code, already reduced to a short identifier, or <see langword="null"/> when it gave none.
    /// </param>
    /// <param name="requestId">
    /// Mercado Pago's request id, already reduced to a short identifier, or <see langword="null"/> when it gave none.
    /// </param>
    public MercadoPagoApiException(
        string operation,
        MercadoPagoFailureKind kind,
        HttpStatusCode? httpStatus = null,
        string? errorCode = null,
        string? requestId = null)
        : base(BuildMessage(operation, kind, httpStatus, errorCode, requestId))
    {
        Kind = kind;
        HttpStatus = httpStatus;
        ErrorCode = errorCode;
        RequestId = requestId;
    }

    /// <summary>Gets why the call failed.</summary>
    public MercadoPagoFailureKind Kind { get; }

    /// <summary>Gets the HTTP status, or <see langword="null"/> when there was no usable response.</summary>
    public HttpStatusCode? HttpStatus { get; }

    /// <summary>Gets Mercado Pago's error code (for example <c>bad_request</c>), or <see langword="null"/>.</summary>
    public string? ErrorCode { get; }

    /// <summary>
    /// Gets Mercado Pago's request id, which Mercado Pago support can look up, or <see langword="null"/>.
    /// </summary>
    public string? RequestId { get; }

    /// <summary>Builds the message from the parts that are safe to show.</summary>
    /// <param name="operation">What was being done.</param>
    /// <param name="kind">Why the call failed.</param>
    /// <param name="httpStatus">The HTTP status, or <see langword="null"/>.</param>
    /// <param name="errorCode">Mercado Pago's error code, or <see langword="null"/>.</param>
    /// <param name="requestId">Mercado Pago's request id, or <see langword="null"/>.</param>
    /// <returns>The message.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a defined kind.</exception>
    private static string BuildMessage(
        string operation,
        MercadoPagoFailureKind kind,
        HttpStatusCode? httpStatus,
        string? errorCode,
        string? requestId)
    {
        var reason = kind switch
        {
            MercadoPagoFailureKind.Transport => "no usable response",
            MercadoPagoFailureKind.Unauthorized
                or MercadoPagoFailureKind.RateLimited
                or MercadoPagoFailureKind.Unavailable
                or MercadoPagoFailureKind.Rejected => $"HTTP {(int?)httpStatus}",
            MercadoPagoFailureKind.UnexpectedAnswer => "unexpected answer",
            MercadoPagoFailureKind.IncompleteList => "the result list is incomplete",
            MercadoPagoFailureKind.RefundNotDone => "the refund was not made",
            MercadoPagoFailureKind.RefundUnidentified => "the earlier refund cannot be identified",
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Not a Mercado Pago failure kind."),
        };
        var code = string.IsNullOrEmpty(errorCode) ? string.Empty : $" {errorCode}";
        var request = string.IsNullOrEmpty(requestId) ? string.Empty : $" (request id {requestId})";
        return $"Mercado Pago {operation} failed: {reason}{code}{request}.";
    }
}
