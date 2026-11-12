using System.Net;
using System.Net.Http.Headers;
using System.Text;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Tests.Support;

/// <summary>
/// The fake Mercado Pago: answers canned JSON per method and path and records every request. A route with several
/// replies answers them in order and repeats the last one; a request to a route nobody set up fails the test loudly.
/// </summary>
internal sealed class FakeHttpMessageHandler : HttpMessageHandler
{
    /// <summary>The queued replies per <c>METHOD path</c> route.</summary>
    private readonly Dictionary<string, Queue<FakeReply>> _routes = new();

    /// <summary>Completes the first time a request reaches a route that never answers.</summary>
    private readonly TaskCompletionSource _hanging = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Gets every request received, in order.</summary>
    public List<RecordedRequest> Requests { get; } = new();

    /// <summary>Gets a task that completes once a request waits on a route set up with <see cref="Hang"/>.</summary>
    public Task Hanging => _hanging.Task;

    /// <summary>Sets up the reply a route gives; later calls for the same route add to its sequence.</summary>
    /// <param name="method">The HTTP method of the route.</param>
    /// <param name="path">The absolute path of the route, without the query.</param>
    /// <param name="status">The status to answer.</param>
    /// <param name="body">The JSON body to answer.</param>
    /// <param name="requestId">
    /// The <c>X-Request-Id</c> header to answer with, or <see langword="null"/> for none.
    /// </param>
    public void Reply(HttpMethod method, string path, HttpStatusCode status, string body, string? requestId = null)
    {
        Enqueue(method, path, new FakeReply(status, body, null, requestId));
    }

    /// <summary>Sets up a reply whose body is sent without a known length, like a chunked answer.</summary>
    /// <param name="method">The HTTP method of the route.</param>
    /// <param name="path">The absolute path of the route, without the query.</param>
    /// <param name="status">The status to answer.</param>
    /// <param name="body">The JSON body to answer.</param>
    public void ReplyUnsized(HttpMethod method, string path, HttpStatusCode status, string body)
    {
        Enqueue(method, path, new FakeReply(status, body, Unsized: true));
    }

    /// <summary>
    /// Sets up a reply whose answer arrives but whose body cannot be read: its stream throws as soon as it is read,
    /// like a connection that breaks while the body is received. With an announced length it also shows a long answer
    /// without one being built, and proves the body is not read when the length alone is enough to refuse it.
    /// </summary>
    /// <param name="method">The HTTP method of the route.</param>
    /// <param name="path">The absolute path of the route, without the query.</param>
    /// <param name="status">The status to answer.</param>
    /// <param name="failure">The exception the body stream throws when it is read.</param>
    /// <param name="announcedLength">
    /// The <c>Content-Length</c> the answer announces, or <see langword="null"/> for none.
    /// </param>
    public void ReplyUnreadable(
        HttpMethod method,
        string path,
        HttpStatusCode status,
        Exception failure,
        long? announcedLength = null)
    {
        Enqueue(
            method,
            path,
            new FakeReply(status, string.Empty, BodyThrows: failure, AnnouncedLength: announcedLength));
    }

    /// <summary>
    /// Sets up a success reply that claims to come from another address than the one asked, as after a redirect.
    /// </summary>
    /// <param name="method">The HTTP method of the route.</param>
    /// <param name="path">The absolute path of the route, without the query.</param>
    /// <param name="servedFrom">The address the answer claims to come from.</param>
    /// <param name="body">The JSON body to answer.</param>
    public void ReplyServedFrom(HttpMethod method, string path, string servedFrom, string body)
    {
        Enqueue(method, path, new FakeReply(HttpStatusCode.OK, body, ServedFrom: servedFrom));
    }

    /// <summary>
    /// Sets up a route that fails the way a broken connection or a timeout does, by throwing instead of answering.
    /// </summary>
    /// <param name="method">The HTTP method of the route.</param>
    /// <param name="path">The absolute path of the route, without the query.</param>
    /// <param name="failure">The exception to throw.</param>
    public void Fail(HttpMethod method, string path, Exception failure)
    {
        Enqueue(method, path, new FakeReply(HttpStatusCode.InternalServerError, string.Empty, failure));
    }

    /// <summary>Sets up a route that never answers, until the request is cancelled.</summary>
    /// <param name="method">The HTTP method of the route.</param>
    /// <param name="path">The absolute path of the route, without the query.</param>
    public void Hang(HttpMethod method, string path)
    {
        Enqueue(method, path, new FakeReply(HttpStatusCode.OK, string.Empty, Hangs: true));
    }

    /// <summary>Counts the requests received on a route.</summary>
    /// <param name="method">The HTTP method of the route.</param>
    /// <param name="path">The absolute path of the route.</param>
    /// <returns>How many requests came.</returns>
    public int Count(HttpMethod method, string path)
    {
        return Requests.Count(r => r.Method == method && r.Path == path);
    }

    /// <summary>Answers a request from the canned routes and records it.</summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The canned response.</returns>
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        // A real handler stops for a token that is already cancelled; the fake does the same, to test cancellation.
        cancellationToken.ThrowIfCancellationRequested();
        var uri = request.RequestUri ?? throw new InvalidOperationException("The request has no address.");
        var headers = request.Headers
            .Concat(request.Content?.Headers ?? Enumerable.Empty<KeyValuePair<string, IEnumerable<string>>>())
            .ToDictionary(h => h.Key, h => string.Join(",", h.Value), StringComparer.OrdinalIgnoreCase);
        var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
        Requests.Add(new RecordedRequest(request.Method, uri.Host, uri.AbsolutePath, uri.Query, headers, body));

        var key = $"{request.Method} {uri.AbsolutePath}";
        if (!_routes.TryGetValue(key, out var queue))
        {
            throw new InvalidOperationException($"The fake Mercado Pago has no reply for {key}.");
        }

        var reply = queue.Count > 1 ? queue.Dequeue() : queue.Peek();
        if (reply.Throws is not null)
        {
            throw reply.Throws;
        }

        if (reply.Hangs)
        {
            _hanging.TrySetResult();
            await Task.Delay(Timeout.Infinite, cancellationToken);
        }

        // A real handler tells the response which request it answered, which is the last one after a redirect.
        var response = new HttpResponseMessage(reply.Status)
        {
            Content = ContentOf(reply),
            RequestMessage = reply.ServedFrom is null
                ? request
                : new HttpRequestMessage(request.Method, new Uri(reply.ServedFrom)),
        };
        if (reply.RequestId is not null)
        {
            response.Headers.Add("X-Request-Id", reply.RequestId);
        }

        return response;
    }

    /// <summary>
    /// Builds the content of a reply: sized by default, without a known length when the reply asks, and with a body
    /// that throws when the reply says its connection breaks.
    /// </summary>
    /// <param name="reply">The reply.</param>
    /// <returns>The content.</returns>
    private static HttpContent ContentOf(FakeReply reply)
    {
        if (reply.BodyThrows is not null)
        {
            return StreamedContent(new UnreadableStream(reply.BodyThrows), reply.AnnouncedLength);
        }

        if (!reply.Unsized)
        {
            return new StringContent(reply.Body, Encoding.UTF8, "application/json");
        }

        return StreamedContent(new ForwardOnlyStream(Encoding.UTF8.GetBytes(reply.Body)), null);
    }

    /// <summary>Wraps a stream that cannot seek as JSON content, with the length it announces, if any.</summary>
    /// <param name="stream">The stream the body is read from.</param>
    /// <param name="announcedLength">The <c>Content-Length</c> to announce, or <see langword="null"/> for none.</param>
    /// <returns>The content.</returns>
    private static StreamContent StreamedContent(Stream stream, long? announcedLength)
    {
        var content = new StreamContent(stream);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        if (announcedLength is { } length)
        {
            content.Headers.ContentLength = length;
        }

        return content;
    }

    /// <summary>Adds a reply to the sequence of a route.</summary>
    /// <param name="method">The HTTP method of the route.</param>
    /// <param name="path">The absolute path of the route, without the query.</param>
    /// <param name="reply">The reply.</param>
    private void Enqueue(HttpMethod method, string path, FakeReply reply)
    {
        var key = $"{method} {path}";
        if (!_routes.TryGetValue(key, out var queue))
        {
            queue = new Queue<FakeReply>();
            _routes[key] = queue;
        }

        queue.Enqueue(reply);
    }
}
