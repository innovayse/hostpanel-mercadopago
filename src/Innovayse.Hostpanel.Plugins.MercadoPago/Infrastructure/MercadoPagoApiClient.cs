using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.MercadoPago.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.MercadoPago.Domain;
using Innovayse.Hostpanel.Plugins.MercadoPago.Domain.Enums;
using Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure.Dtos;
using Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure.Exceptions;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure;

/// <summary>
/// Low-level HTTP client for the Mercado Pago APIs this plugin uses: checkout preferences, the payment search and
/// refunds. It turns every failure into a <see cref="MercadoPagoApiException"/> and never logs or reports the access
/// token or a response body.
/// </summary>
internal sealed class MercadoPagoApiClient : IMercadoPagoApi
{
    /// <summary>The media type of every request body and of the answer this plugin asks for.</summary>
    private const string JsonMediaType = "application/json";

    /// <summary>The scheme of the access token.</summary>
    private const string BearerScheme = "Bearer";

    /// <summary>
    /// The header that makes a refund call safe to repeat: a repeat under the same key returns the first answer.
    /// </summary>
    private const string IdempotencyHeader = "X-Idempotency-Key";

    /// <summary>The response header that carries the id Mercado Pago support can look a call up by.</summary>
    private const string RequestIdHeader = "X-Request-Id";

    /// <summary>The longest one call to Mercado Pago may take before it counts as a transport failure.</summary>
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(30);

    /// <summary>How the JSON answers of Mercado Pago are read: property names are given on the wire records.</summary>
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    /// <summary>HTTP client used for every call to Mercado Pago.</summary>
    private readonly HttpClient _http;

    /// <summary>The access token that authorises every call; never written to a log, a message or a string.</summary>
    private readonly string _accessToken;

    /// <summary>Structured logger; the token and bodies are never logged.</summary>
    private readonly ILogger _logger;

    /// <summary>Initializes the client.</summary>
    /// <param name="http">HTTP client used for every call.</param>
    /// <param name="accessToken">The access token of the mode; not empty.</param>
    /// <param name="logger">Structured logger.</param>
    /// <exception cref="ArgumentException"><paramref name="accessToken"/> is empty.</exception>
    public MercadoPagoApiClient(HttpClient http, string accessToken, ILogger logger)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accessToken);

        _http = http;
        _accessToken = accessToken;
        _logger = logger;
    }

    /// <inheritdoc/>
    /// <exception cref="MercadoPagoApiException">
    /// Mercado Pago refused the call, could not be reached, or answered nothing usable.
    /// </exception>
    public async Task<MercadoPagoPreference> CreatePreferenceAsync(
        PaymentInstruction instruction, MercadoPagoCurrency currency, CancellationToken ct)
    {
        var body = MercadoPagoRequests.CreatePreference(instruction, currency);
        var text = await SendAsync(
            HttpMethod.Post, MercadoPagoEndpoints.Preferences, MercadoPagoOperations.CreatePreference, body, null, ct);
        return Read<MercadoPagoPreferenceWire>(text, MercadoPagoOperations.CreatePreference).ToDomain();
    }

    /// <inheritdoc/>
    /// <exception cref="MercadoPagoApiException">
    /// Mercado Pago refused the call or could not be reached, or holds more payments than the one page: the list would
    /// then be incomplete and could not prove a payment.
    /// </exception>
    public async Task<IReadOnlyList<MercadoPagoPayment>> FindPaymentsAsync(
        string externalReference, CancellationToken ct)
    {
        var text = await SendAsync(
            HttpMethod.Get,
            MercadoPagoEndpoints.PaymentsOf(externalReference),
            MercadoPagoOperations.SearchPayments,
            null,
            null,
            ct);
        var page = Read<MercadoPagoSearchWire>(text, MercadoPagoOperations.SearchPayments);
        var results = page.Results ?? [];
        if (page.Paging?.Total is { } total && total > results.Count)
        {
            throw new MercadoPagoApiException(
                MercadoPagoOperations.SearchPayments, MercadoPagoFailureKind.IncompletePaymentList);
        }

        return results.Select(payment => payment.ToDomain()).ToList();
    }

    /// <inheritdoc/>
    /// <exception cref="MercadoPagoApiException">
    /// Mercado Pago refused the call, could not be reached, or answered nothing usable.
    /// </exception>
    public async Task<MercadoPagoRefund> CreateRefundAsync(
        string paymentId, MercadoPagoCurrency currency, long amountMinor, string idempotencyKey, CancellationToken ct)
    {
        var body = MercadoPagoRequests.Refund(currency, amountMinor);
        var text = await SendAsync(
            HttpMethod.Post,
            MercadoPagoEndpoints.RefundsOf(paymentId),
            MercadoPagoOperations.CreateRefund,
            body,
            idempotencyKey,
            ct);
        return Read<MercadoPagoRefundWire>(text, MercadoPagoOperations.CreateRefund).ToDomain();
    }

    /// <summary>Sends an authorised call and returns the body of a success answer.</summary>
    /// <param name="method">The HTTP method.</param>
    /// <param name="path">The path below the API host, with its query.</param>
    /// <param name="operation">What is being done, for the error message.</param>
    /// <param name="jsonBody">The JSON body, or <see langword="null"/> for none.</param>
    /// <param name="idempotencyKey">The idempotency key, or <see langword="null"/> for a call that needs none.</param>
    /// <param name="ct">
    /// Cancellation token of the caller; a cancellation the caller asked for stays a cancellation.
    /// </param>
    /// <returns>The response body text.</returns>
    /// <exception cref="MercadoPagoApiException">
    /// Mercado Pago answered with a failure status, or could not be reached in time.
    /// </exception>
    private async Task<string> SendAsync(
        HttpMethod method,
        string path,
        string operation,
        string? jsonBody,
        string? idempotencyKey,
        CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, new Uri(MercadoPagoEndpoints.BaseAddress + path));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(JsonMediaType));
        request.Headers.Authorization = new AuthenticationHeaderValue(BearerScheme, _accessToken);
        if (idempotencyKey is not null)
        {
            request.Headers.TryAddWithoutValidation(IdempotencyHeader, idempotencyKey);
        }

        if (jsonBody is not null)
        {
            request.Content = new StringContent(jsonBody, Encoding.UTF8, JsonMediaType);
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(RequestTimeout);
        try
        {
            using var response = await _http.SendAsync(request, timeout.Token);
            var text = await response.Content.ReadAsStringAsync(timeout.Token);
            if (response.IsSuccessStatusCode)
            {
                return text;
            }

            throw Failure(operation, response.StatusCode, RequestIdOf(response), text);
        }
        catch (OperationCanceledException ex) when (!ct.IsCancellationRequested)
        {
            // Only the timeout fired: the caller did not cancel.
            _logger.LogWarning("Mercado Pago {Operation} timed out", operation);
            throw new MercadoPagoApiException(operation, MercadoPagoFailureKind.Transport, innerException: ex);
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning(
                "Mercado Pago {Operation} could not reach Mercado Pago: {Reason}", operation, ex.GetType().Name);
            throw new MercadoPagoApiException(operation, MercadoPagoFailureKind.Transport, innerException: ex);
        }
    }

    /// <summary>Reads the request id Mercado Pago put on an answer.</summary>
    /// <param name="response">The response.</param>
    /// <returns>The first request id, or <see langword="null"/> when there is none.</returns>
    private static string? RequestIdOf(HttpResponseMessage response)
    {
        return response.Headers.TryGetValues(RequestIdHeader, out var values) ? values.FirstOrDefault() : null;
    }

    /// <summary>Builds the exception for a failure answer, taking only the error code from the body.</summary>
    /// <param name="operation">What was being done.</param>
    /// <param name="status">The HTTP status.</param>
    /// <param name="requestId">The request id of the answer, or <see langword="null"/>.</param>
    /// <param name="text">The response body text; read for the one safe field and discarded.</param>
    /// <returns>The exception.</returns>
    private MercadoPagoApiException Failure(string operation, HttpStatusCode status, string? requestId, string text)
    {
        string? code = null;
        try
        {
            code = JsonSerializer.Deserialize<MercadoPagoErrorWire>(text, JsonOptions)?.Error;
        }
        catch (JsonException)
        {
            // An HTML or empty error page: the status alone is reported.
        }

        _logger.LogWarning(
            "Mercado Pago {Operation} answered HTTP {Status} {ErrorCode} (request id {RequestId})",
            operation,
            (int)status,
            code,
            requestId);
        return new MercadoPagoApiException(operation, MercadoPagoFailureKind.Refused, status, code, requestId);
    }

    /// <summary>Reads a success body into the resource it carries.</summary>
    /// <typeparam name="T">The wire record of the resource.</typeparam>
    /// <param name="text">The response body text.</param>
    /// <param name="operation">What was being done, for the error message.</param>
    /// <returns>The resource.</returns>
    /// <exception cref="MercadoPagoApiException">The body is not the JSON the call promises.</exception>
    private static T Read<T>(string text, string operation)
        where T : class
    {
        try
        {
            return JsonSerializer.Deserialize<T>(text, JsonOptions)
                ?? throw new MercadoPagoApiException(operation, MercadoPagoFailureKind.UnexpectedAnswer);
        }
        catch (JsonException ex)
        {
            throw new MercadoPagoApiException(operation, MercadoPagoFailureKind.UnexpectedAnswer, innerException: ex);
        }
    }
}
