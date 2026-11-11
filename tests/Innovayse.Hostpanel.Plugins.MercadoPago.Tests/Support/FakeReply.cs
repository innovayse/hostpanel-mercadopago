using System.Net;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Tests.Support;

/// <summary>One canned answer of the fake Mercado Pago.</summary>
/// <param name="Status">The HTTP status to answer.</param>
/// <param name="Body">The JSON body to answer.</param>
/// <param name="Throws">
/// An exception to throw instead of answering, standing for a broken connection or a timeout; <see langword="null"/> to
/// answer with the status and the body.
/// </param>
/// <param name="RequestId">
/// The value of the <c>X-Request-Id</c> header to answer with, or <see langword="null"/> for none.
/// </param>
internal sealed record FakeReply(
    HttpStatusCode Status, string Body, Exception? Throws = null, string? RequestId = null);
