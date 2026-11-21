using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Http;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.MercadoPago.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.MercadoPago.Domain;
using Innovayse.Hostpanel.Plugins.MercadoPago.Domain.Enums;
using Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure.Dtos;
using Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure.Exceptions;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure;

/// <summary>
/// Low-level HTTP client for the Mercado Pago APIs this plugin uses: the account read, checkout preferences, the
/// payment search and read, and refunds. It turns every failure into a <see cref="MercadoPagoApiException"/> and never logs or
/// reports the access token, a response body or the text of a transport exception. An answer is accepted only from
/// the API host itself, and only up to <see cref="MaxResponseBytes"/>.
/// </summary>
internal sealed class MercadoPagoApiClient : IMercadoPagoApi
{
    /// <summary>
    /// The most bytes of one answer this client reads. A page of 50 payments is far smaller; a longer answer is not
    /// what the call promises and is refused instead of being held in memory.
    /// </summary>
    public const int MaxResponseBytes = 4 * 1024 * 1024;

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

    /// <summary>The first HTTP status that means Mercado Pago failed on its own side.</summary>
    private const int FirstServerErrorStatus = 500;

    /// <summary>
    /// The longest the sending of one call, and then the reading of its answer, may each take before it counts as a
    /// transport failure.
    /// </summary>
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(30);

    /// <summary>The address every answer must come from: the API host over https.</summary>
    private static readonly Uri ApiOrigin = new(MercadoPagoEndpoints.BaseAddress);

    /// <summary>HTTP client used for every call to Mercado Pago.</summary>
    private readonly HttpClient _http;

    /// <summary>The access token that authorises every call; never written to a log, a message or a string.</summary>
    private readonly string _accessToken;

    /// <summary>Structured logger; the token and bodies are never logged.</summary>
    private readonly ILogger _logger;

    /// <summary>Sends the calls with a deadline and reads their answers with a limit.</summary>
    private readonly PluginHttp _pluginHttp;

    /// <summary>Initializes the client.</summary>
    /// <param name="http">HTTP client used for every call.</param>
    /// <param name="accessToken">The access token of the mode; not empty.</param>
    /// <param name="logger">Structured logger.</param>
    /// <param name="pluginHttp">Sends the calls with a deadline and reads their answers with a limit.</param>
    /// <exception cref="ArgumentException"><paramref name="accessToken"/> is empty.</exception>
    public MercadoPagoApiClient(HttpClient http, string accessToken, ILogger logger, PluginHttp pluginHttp)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accessToken);

        _http = http;
        _accessToken = accessToken;
        _logger = logger;
        _pluginHttp = pluginHttp;
    }

    /// <inheritdoc/>
    /// <exception cref="MercadoPagoApiException">
    /// Mercado Pago refused the call, could not be reached, or answered nothing usable.
    /// </exception>
    public async Task<MercadoPagoAccount> ReadAccountAsync(CancellationToken ct)
    {
        var text = await SendAsync(
            HttpMethod.Get,
            MercadoPagoEndpoints.Account,
            MercadoPagoOperations.ReadAccount,
            null,
            null,
            ct);
        return MercadoPagoMapper.ToDomain(Read<MercadoPagoAccountWire>(text, MercadoPagoOperations.ReadAccount));
    }

    /// <inheritdoc/>
    /// <exception cref="MercadoPagoApiException">
    /// Mercado Pago refused the call, could not be reached, or answered nothing usable.
    /// </exception>
    public async Task<MercadoPagoPreference> CreatePreferenceAsync(
        PaymentInstruction instruction,
        MercadoPagoCurrency currency,
        DateTimeOffset createdAt,
        MercadoPagoCheckoutSettings checkout,
        string? notificationUrl,
        CancellationToken ct)
    {
        var body = MercadoPagoRequests.CreatePreference(instruction, currency, createdAt, checkout, notificationUrl);
        var text = await SendAsync(
            HttpMethod.Post,
            MercadoPagoEndpoints.Preferences,
            MercadoPagoOperations.CreatePreference,
            body,
            null,
            ct);
        return MercadoPagoMapper.ToDomain(
            Read<MercadoPagoPreferenceWire>(text, MercadoPagoOperations.CreatePreference));
    }

    /// <inheritdoc/>
    /// <exception cref="MercadoPagoApiException">
    /// Mercado Pago refused the call, could not be reached, or answered nothing usable.
    /// </exception>
    public async Task EndPreferenceAsync(string preferenceId, DateTimeOffset endsAt, CancellationToken ct)
    {
        var body = MercadoPagoRequests.EndPreference(endsAt);
        var text = await SendAsync(
            HttpMethod.Put,
            MercadoPagoEndpoints.PreferenceOf(preferenceId),
            MercadoPagoOperations.EndPreference,
            body,
            null,
            ct);

        // The answer is the updated preference; reading it proves the answer is the JSON the call promises.
        _ = Read<MercadoPagoPreferenceWire>(text, MercadoPagoOperations.EndPreference);
    }

    /// <inheritdoc/>
    /// <exception cref="MercadoPagoApiException">
    /// Mercado Pago refused the call or could not be reached, holds more preferences than the one page or does not say
    /// how many it holds (the list would then be incomplete), or lists an entry that is empty.
    /// </exception>
    public async Task<IReadOnlyList<MercadoPagoPreference>> FindPreferencesAsync(
        string externalReference,
        CancellationToken ct)
    {
        var text = await SendAsync(
            HttpMethod.Get,
            MercadoPagoEndpoints.PreferencesOf(externalReference),
            MercadoPagoOperations.SearchPreferences,
            null,
            null,
            ct);
        var page = Read<MercadoPagoPreferenceSearchWire>(text, MercadoPagoOperations.SearchPreferences);
        var elements = RequireEntries(page.Elements, MercadoPagoOperations.SearchPreferences);
        EnsureComplete(page.Total, elements.Count, MercadoPagoOperations.SearchPreferences);
        return elements.Select(MercadoPagoMapper.ToDomain).ToList();
    }

    /// <inheritdoc/>
    /// <exception cref="MercadoPagoApiException">
    /// Mercado Pago refused the call or could not be reached, holds more payments than the one page or does not say
    /// how many it holds (the list would then be incomplete and could not prove a payment), or lists an entry that is
    /// empty.
    /// </exception>
    public async Task<IReadOnlyList<MercadoPagoPayment>> FindPaymentsAsync(
        string externalReference,
        CancellationToken ct)
    {
        var text = await SendAsync(
            HttpMethod.Get,
            MercadoPagoEndpoints.PaymentsOf(externalReference),
            MercadoPagoOperations.SearchPayments,
            null,
            null,
            ct);
        var page = Read<MercadoPagoSearchWire>(text, MercadoPagoOperations.SearchPayments);
        var results = RequireEntries(page.Results, MercadoPagoOperations.SearchPayments);
        EnsureComplete(page.Paging?.Total, results.Count, MercadoPagoOperations.SearchPayments);
        return results.Select(MercadoPagoMapper.ToDomain).ToList();
    }

    /// <inheritdoc/>
    /// <exception cref="MercadoPagoApiException">
    /// Mercado Pago refused the call, could not be reached, or answered nothing usable.
    /// </exception>
    public async Task<MercadoPagoPayment> GetPaymentAsync(string paymentId, CancellationToken ct)
    {
        var text = await SendAsync(
            HttpMethod.Get,
            MercadoPagoEndpoints.PaymentOf(paymentId),
            MercadoPagoOperations.GetPayment,
            null,
            null,
            ct);
        return MercadoPagoMapper.ToDomain(Read<MercadoPagoPaymentWire>(text, MercadoPagoOperations.GetPayment));
    }

    /// <inheritdoc/>
    /// <exception cref="MercadoPagoApiException">
    /// Mercado Pago refused the call, could not be reached, or answered nothing usable, or lists an entry that is
    /// empty.
    /// </exception>
    public async Task<IReadOnlyList<MercadoPagoRefund>> FindRefundsAsync(string paymentId, CancellationToken ct)
    {
        var text = await SendAsync(
            HttpMethod.Get,
            MercadoPagoEndpoints.RefundsOf(paymentId),
            MercadoPagoOperations.ListRefunds,
            null,
            null,
            ct);
        var refunds = Read<List<MercadoPagoRefundWire?>>(text, MercadoPagoOperations.ListRefunds);
        return RequireEntries(refunds, MercadoPagoOperations.ListRefunds)
            .Select(MercadoPagoMapper.ToDomain)
            .ToList();
    }

    /// <inheritdoc/>
    /// <exception cref="MercadoPagoApiException">
    /// Mercado Pago refused the call, could not be reached, or answered nothing usable.
    /// </exception>
    public async Task<MercadoPagoRefund> CreateRefundAsync(
        string paymentId,
        MercadoPagoCurrency currency,
        long amountMinor,
        string idempotencyKey,
        CancellationToken ct)
    {
        var body = MercadoPagoRequests.Refund(currency, amountMinor);
        var text = await SendAsync(
            HttpMethod.Post,
            MercadoPagoEndpoints.RefundsOf(paymentId),
            MercadoPagoOperations.CreateRefund,
            body,
            idempotencyKey,
            ct);
        return MercadoPagoMapper.ToDomain(Read<MercadoPagoRefundWire>(text, MercadoPagoOperations.CreateRefund));
    }

    /// <summary>
    /// Refuses a search page that cannot be proven complete: one without a total, or whose total is larger than the
    /// entries it holds. A list that may miss an entry must not decide whether an order is paid or expired.
    /// </summary>
    /// <param name="total">The total the page states, or <see langword="null"/> when it stated none.</param>
    /// <param name="count">How many entries the page holds.</param>
    /// <param name="operation">What was being done, for the error message.</param>
    /// <exception cref="MercadoPagoApiException">The page is not proven complete.</exception>
    private static void EnsureComplete(long? total, int count, string operation)
    {
        if (total is not { } stated || stated > count)
        {
            throw new MercadoPagoApiException(operation, MercadoPagoFailureKind.IncompleteList);
        }
    }

    /// <summary>
    /// Takes the entries of a list answer as they are, an absent list as an empty one, and refuses a list that holds an
    /// empty entry: such an answer is not the one the call promises, and skipping the entry would hide a payment.
    /// </summary>
    /// <typeparam name="T">The wire record of one entry.</typeparam>
    /// <param name="entries">The list as read; may be <see langword="null"/> when the answer had none.</param>
    /// <param name="operation">What was being done, for the error message.</param>
    /// <returns>The entries, none of them empty.</returns>
    /// <exception cref="MercadoPagoApiException">An entry of the list is empty.</exception>
    private static IReadOnlyList<T> RequireEntries<T>(IReadOnlyList<T?>? entries, string operation)
        where T : class
    {
        if (entries is null)
        {
            return [];
        }

        var present = entries.OfType<T>().ToList();
        if (present.Count != entries.Count)
        {
            throw new MercadoPagoApiException(operation, MercadoPagoFailureKind.UnexpectedAnswer);
        }

        return present;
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
    /// Mercado Pago answered with a failure status, could not be reached in time, answered from another address, or
    /// answered more than <see cref="MaxResponseBytes"/>.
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

        try
        {
            using var response = await _pluginHttp.SendAsync(_http, request, RequestTimeout, ct);
            PluginHttp.EnsureFinalHost(response, ApiOrigin);
            var text = await ReadTextAsync(response, ct);
            if (response.IsSuccessStatusCode)
            {
                return text ?? throw TooLong(operation);
            }

            throw Failure(operation, response.StatusCode, RequestIdOf(response), text ?? string.Empty);
        }
        catch (PluginHttpException ex)
        {
            throw Fault(operation, ex.Fault);
        }
    }

    /// <summary>
    /// Turns a failure of the shared HTTP helper into this client's exception, and logs it without the cause, which
    /// can repeat an address, a header or a token.
    /// </summary>
    /// <param name="operation">What was being done.</param>
    /// <param name="fault">What went wrong in the helper.</param>
    /// <returns>The exception to throw.</returns>
    private MercadoPagoApiException Fault(string operation, PluginHttpFault fault)
    {
        switch (fault)
        {
            case PluginHttpFault.UnexpectedHost:
                _logger.LogWarning(
                    "Mercado Pago {Operation} was answered from an address that is not the API host", operation);
                return new MercadoPagoApiException(operation, MercadoPagoFailureKind.UnexpectedAnswer);
            case PluginHttpFault.Transport:
                _logger.LogWarning("Mercado Pago {Operation} could not reach Mercado Pago", operation);
                return new MercadoPagoApiException(operation, MercadoPagoFailureKind.Transport);
            case PluginHttpFault.TimedOut:
                _logger.LogWarning("Mercado Pago {Operation} timed out", operation);
                return new MercadoPagoApiException(operation, MercadoPagoFailureKind.Transport);
            default:
                throw new ArgumentOutOfRangeException(nameof(fault), fault, "Unexpected plugin HTTP fault.");
        }
    }

    /// <summary>
    /// Reads the body of an answer as text, up to <see cref="MaxResponseBytes"/>. The announced length is checked
    /// first, and the stream is counted as it is read, so a body that announces nothing or lies about its length is
    /// cut off too.
    /// </summary>
    /// <param name="response">The response, whose headers have been read.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The body as UTF-8 text, or <see langword="null"/> when it is longer than the limit.</returns>
    private async Task<string?> ReadTextAsync(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            var body = await _pluginHttp.ReadBoundedAsync(response, MaxResponseBytes, RequestTimeout, ct);
            return Encoding.UTF8.GetString(body);
        }
        catch (PluginHttpException ex) when (ex.Fault == PluginHttpFault.TooLarge)
        {
            return null;
        }
    }

    /// <summary>Builds the exception for a success answer longer than the limit.</summary>
    /// <param name="operation">What was being done.</param>
    /// <returns>The exception.</returns>
    private MercadoPagoApiException TooLong(string operation)
    {
        _logger.LogWarning("Mercado Pago {Operation} answered more than {Limit} bytes", operation, MaxResponseBytes);
        return new MercadoPagoApiException(operation, MercadoPagoFailureKind.UnexpectedAnswer);
    }

    /// <summary>Reads the request id Mercado Pago put on an answer.</summary>
    /// <param name="response">The response.</param>
    /// <returns>The first request id, or <see langword="null"/> when there is none.</returns>
    private static string? RequestIdOf(HttpResponseMessage response)
    {
        return response.Headers.TryGetValues(RequestIdHeader, out var values) ? values.FirstOrDefault() : null;
    }

    /// <summary>
    /// Builds the exception for a failure answer, taking only the error code from the body. The code and the request id
    /// come from the answer, so each is written down only when it is a short identifier.
    /// </summary>
    /// <param name="operation">What was being done.</param>
    /// <param name="status">The HTTP status.</param>
    /// <param name="requestId">The request id of the answer, or <see langword="null"/>.</param>
    /// <param name="text">
    /// The response body text, read for the one safe field and discarded; empty when the body was longer than the
    /// limit, so only the status is reported.
    /// </param>
    /// <returns>The exception.</returns>
    private MercadoPagoApiException Failure(string operation, HttpStatusCode status, string? requestId, string text)
    {
        string? code = null;
        try
        {
            var wire = JsonSerializer.Deserialize<MercadoPagoErrorWire>(text, MercadoPagoJson.Options);
            code = MercadoPagoText.AsIdentifier(wire?.Error);
        }
        catch (JsonException)
        {
            // An HTML or empty error page: the status alone is reported.
        }

        var safeRequestId = MercadoPagoText.AsIdentifier(requestId);
        _logger.LogWarning(
            "Mercado Pago {Operation} answered HTTP {Status} {ErrorCode} (request id {RequestId})",
            operation,
            (int)status,
            code,
            safeRequestId);
        return new MercadoPagoApiException(operation, KindOf(status), status, code, safeRequestId);
    }

    /// <summary>Tells apart a refusal that will not change from an outage that may pass.</summary>
    /// <param name="status">The HTTP failure status.</param>
    /// <returns>The kind of failure the status means.</returns>
    private static MercadoPagoFailureKind KindOf(HttpStatusCode status)
    {
        return status switch
        {
            HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => MercadoPagoFailureKind.Unauthorized,
            HttpStatusCode.TooManyRequests => MercadoPagoFailureKind.RateLimited,
            _ when (int)status >= FirstServerErrorStatus => MercadoPagoFailureKind.Unavailable,
            _ => MercadoPagoFailureKind.Rejected,
        };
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
            return JsonSerializer.Deserialize<T>(text, MercadoPagoJson.Options)
                ?? throw new MercadoPagoApiException(operation, MercadoPagoFailureKind.UnexpectedAnswer);
        }
        catch (JsonException)
        {
            throw new MercadoPagoApiException(operation, MercadoPagoFailureKind.UnexpectedAnswer);
        }
    }
}
