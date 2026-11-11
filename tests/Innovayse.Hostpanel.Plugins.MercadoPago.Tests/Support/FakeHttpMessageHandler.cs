using System.Net;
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

    /// <summary>Gets every request received, in order.</summary>
    public List<RecordedRequest> Requests { get; } = new();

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
        HttpRequestMessage request, CancellationToken cancellationToken)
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

        var response = new HttpResponseMessage(reply.Status)
        {
            Content = new StringContent(reply.Body, Encoding.UTF8, "application/json"),
        };
        if (reply.RequestId is not null)
        {
            response.Headers.Add("X-Request-Id", reply.RequestId);
        }

        return response;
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
