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
/// <param name="ServedFrom">
/// The address the answer claims to come from, which stands for a redirect the HTTP stack followed;
/// <see langword="null"/> for the address that was asked.
/// </param>
/// <param name="Hangs">
/// <see langword="true"/> to never answer, standing for a server that stops responding; only a cancellation ends it.
/// </param>
/// <param name="Unsized">
/// <see langword="true"/> to send the body from a stream with no known length, so the answer carries no
/// <c>Content-Length</c>.
/// </param>
/// <param name="BodyThrows">
/// An exception the body stream throws as soon as it is read, standing for a connection that breaks while the answer
/// is received; <see langword="null"/> for a body that reads normally.
/// </param>
/// <param name="AnnouncedLength">
/// The <c>Content-Length</c> a body that throws announces, so the client can be shown a long answer without one being
/// built; <see langword="null"/> for none.
/// </param>
internal sealed record FakeReply(
    HttpStatusCode Status,
    string Body,
    Exception? Throws = null,
    string? RequestId = null,
    string? ServedFrom = null,
    bool Hangs = false,
    bool Unsized = false,
    Exception? BodyThrows = null,
    long? AnnouncedLength = null);
