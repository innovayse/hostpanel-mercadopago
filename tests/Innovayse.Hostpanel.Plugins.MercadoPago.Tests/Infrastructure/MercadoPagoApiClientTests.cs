using System.Net;
using Innovayse.Hostpanel.Plugins.MercadoPago.Domain;
using Innovayse.Hostpanel.Plugins.MercadoPago.Domain.Enums;
using Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure;
using Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure.Exceptions;
using Innovayse.Hostpanel.Plugins.MercadoPago.Tests.Support;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Tests.Infrastructure;

/// <summary>
/// The low-level client: authentication, paths, headers, what is read from an answer and what failures reveal.
/// </summary>
public sealed class MercadoPagoApiClientTests
{
    /// <summary>The currency the refund calls are made in.</summary>
    private static readonly MercadoPagoCurrency Pesos = new("ARS", "032", 2);

    /// <summary>Builds a client against a fake Mercado Pago.</summary>
    /// <param name="handler">The fake Mercado Pago.</param>
    /// <param name="logger">The logger the client writes to; none for one that forgets.</param>
    /// <returns>The client.</returns>
    private static MercadoPagoApiClient CreateClient(FakeHttpMessageHandler handler, ILogger? logger = null)
    {
        return new MercadoPagoApiClient(
            new HttpClient(handler), GatewayHarness.TestToken, logger ?? NullLogger.Instance);
    }

    /// <summary>Builds a fake Mercado Pago whose payment search answers with a body.</summary>
    /// <param name="body">The JSON body.</param>
    /// <returns>The fake.</returns>
    private static FakeHttpMessageHandler SearchAnswering(string body)
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(HttpMethod.Get, MercadoPagoSamples.SearchPath, HttpStatusCode.OK, body);
        return handler;
    }

    /// <summary>A search carries the token as a bearer token and asks for JSON, with no idempotency key.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task FindPaymentsAsync_AuthenticatesWithTheBearerToken()
    {
        var handler = SearchAnswering(MercadoPagoSamples.Search());

        await CreateClient(handler).FindPaymentsAsync(MercadoPagoSamples.OrderReference, CancellationToken.None);

        var sent = Assert.Single(handler.Requests);
        Assert.Equal(GatewayHarness.TestAuthorization, sent.Headers["Authorization"]);
        Assert.Equal("application/json", sent.Headers["Accept"]);
        Assert.False(sent.Headers.ContainsKey(MercadoPagoSamples.IdempotencyHeader));
        Assert.Equal("api.mercadopago.com", sent.Host);
    }

    /// <summary>
    /// A search reads the id, the status, the reference, the currency, the amounts and the mode of a payment.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task FindPaymentsAsync_ReadsAPayment()
    {
        var handler = SearchAnswering(
            MercadoPagoSamples.Search(MercadoPagoSamples.Payment(amount: "10.5", refunded: "2.25", liveMode: "true")));

        var payments = await CreateClient(handler)
            .FindPaymentsAsync(MercadoPagoSamples.OrderReference, CancellationToken.None);

        var payment = Assert.Single(payments);
        Assert.Equal(MercadoPagoSamples.PaymentId, payment.Id);
        Assert.Equal("approved", payment.Status);
        Assert.Equal(MercadoPagoPaymentStatus.Approved, payment.State);
        Assert.Equal(MercadoPagoSamples.OrderReference, payment.ExternalReference);
        Assert.Equal("ARS", payment.CurrencyCode);
        Assert.Equal(10.5m, payment.Amount);
        Assert.Equal(2.25m, payment.RefundedAmount);
        Assert.True(payment.LiveMode);
    }

    /// <summary>The status word is read once, exactly: another spelling is an unknown state.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task FindPaymentsAsync_ReadsTheStatusWordExactly()
    {
        var handler = SearchAnswering(
            MercadoPagoSamples.Search(
                MercadoPagoSamples.Payment("in_process"), MercadoPagoSamples.Payment("In_Process", id: "1")));

        var payments = await CreateClient(handler)
            .FindPaymentsAsync(MercadoPagoSamples.OrderReference, CancellationToken.None);

        Assert.Equal(
            new[] { MercadoPagoPaymentStatus.InProcess, MercadoPagoPaymentStatus.Unknown },
            payments.Select(p => p.State).ToArray());
    }

    /// <summary>
    /// An id written as text is read as it is, and an id that is neither a whole number nor text is unknown.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task FindPaymentsAsync_ReadsAnIdWrittenAsTextAndRefusesOtherIds()
    {
        var handler = SearchAnswering(
            MercadoPagoSamples.Search(
                MercadoPagoSamples.Payment(id: "\"abc\""),
                MercadoPagoSamples.Payment(id: "true"),
                MercadoPagoSamples.Payment(id: "99999999999999999999")));

        var payments = await CreateClient(handler)
            .FindPaymentsAsync(MercadoPagoSamples.OrderReference, CancellationToken.None);

        Assert.Equal(new string?[] { "abc", null, null }, payments.Select(p => p.Id).ToArray());
    }

    /// <summary>
    /// An amount that does not fit a decimal makes that amount unknown and not the whole answer unreadable.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task FindPaymentsAsync_ReadsAnAmountThatDoesNotFitAsUnknown()
    {
        var handler = SearchAnswering(
            MercadoPagoSamples.Search(MercadoPagoSamples.Payment(amount: "1E+30", refunded: "\"x\"")));

        var payments = await CreateClient(handler)
            .FindPaymentsAsync(MercadoPagoSamples.OrderReference, CancellationToken.None);

        var payment = Assert.Single(payments);
        Assert.Null(payment.Amount);
        Assert.Null(payment.RefundedAmount);
    }

    /// <summary>
    /// A search answer that states no total cannot be proven complete, so it is raised and not read as it is.
    /// </summary>
    /// <param name="body">The body of the answer.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("{\"results\":[]}")]
    [InlineData("{\"paging\":{},\"results\":[]}")]
    [InlineData("{\"paging\":null,\"results\":[]}")]
    public async Task FindPaymentsAsync_RaisesAnAnswerWithoutAPagingTotal(string body)
    {
        var handler = SearchAnswering(body);

        var ex = await Assert.ThrowsAsync<MercadoPagoApiException>(
            () => CreateClient(handler).FindPaymentsAsync(MercadoPagoSamples.OrderReference, CancellationToken.None));

        Assert.Equal(MercadoPagoFailureKind.IncompleteList, ex.Kind);
        Assert.Equal("Mercado Pago search payments failed: the result list is incomplete.", ex.Message);
    }

    /// <summary>A total larger than the results the page holds is raised as an incomplete list.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task FindPaymentsAsync_RaisesAPageSmallerThanItsTotal()
    {
        var handler = SearchAnswering(MercadoPagoSamples.Search(2, MercadoPagoSamples.Payment()));

        var ex = await Assert.ThrowsAsync<MercadoPagoApiException>(
            () => CreateClient(handler).FindPaymentsAsync(MercadoPagoSamples.OrderReference, CancellationToken.None));

        Assert.Equal(MercadoPagoFailureKind.IncompleteList, ex.Kind);
    }

    /// <summary>A search answer with a total of zero and no result list is an empty list.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task FindPaymentsAsync_ReadsAMissingResultListAsEmpty_WhenTheTotalIsZero()
    {
        var handler = SearchAnswering("{\"paging\":{\"total\":0}}");

        var payments = await CreateClient(handler)
            .FindPaymentsAsync(MercadoPagoSamples.OrderReference, CancellationToken.None);

        Assert.Empty(payments);
    }

    /// <summary>A preference search reads the id, whether it expires, and when.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task FindPreferencesAsync_ReadsTheExpiryOfEachPreference()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(
            HttpMethod.Get,
            MercadoPagoSamples.PreferenceSearchPath,
            HttpStatusCode.OK,
            MercadoPagoSamples.PreferenceSearch(
                MercadoPagoSamples.PreferenceEntry(MercadoPagoSamples.PastExpiry),
                MercadoPagoSamples.PreferenceEntry(null)));

        var preferences = await CreateClient(handler)
            .FindPreferencesAsync(MercadoPagoSamples.OrderReference, CancellationToken.None);

        Assert.Equal(2, preferences.Count);
        Assert.True(preferences[0].HasExpired(FixedTimeProvider.Instant));
        Assert.False(preferences[1].HasExpired(FixedTimeProvider.Instant));
        Assert.Equal("100-abc", preferences[0].Id);
    }

    /// <summary>A preference search that does not state a total is raised as an incomplete list.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task FindPreferencesAsync_RaisesAnAnswerWithoutAPagingTotal()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(
            HttpMethod.Get, MercadoPagoSamples.PreferenceSearchPath, HttpStatusCode.OK, "{\"elements\":[]}");

        var ex = await Assert.ThrowsAsync<MercadoPagoApiException>(
            () => CreateClient(handler)
                .FindPreferencesAsync(MercadoPagoSamples.OrderReference, CancellationToken.None));

        Assert.Equal(MercadoPagoFailureKind.IncompleteList, ex.Kind);
        Assert.Equal("Mercado Pago search preferences failed: the result list is incomplete.", ex.Message);
    }

    /// <summary>An account is a test user only when its tags say so, exactly.</summary>
    /// <param name="tags">The tags of the account, separated by a comma.</param>
    /// <param name="expected">Whether the account is a test user.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("test_user", true)]
    [InlineData("seller,test_user", true)]
    [InlineData("", false)]
    [InlineData("seller", false)]
    [InlineData("TEST_USER", false)]
    [InlineData("test_user_1", false)]
    public async Task ReadAccountAsync_IsATestUserOnlyWhenTheTagSaysSo(string tags, bool expected)
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(
            HttpMethod.Get,
            MercadoPagoSamples.AccountPath,
            HttpStatusCode.OK,
            MercadoPagoSamples.Account(tags.Split(',', StringSplitOptions.RemoveEmptyEntries)));

        var account = await CreateClient(handler).ReadAccountAsync(CancellationToken.None);

        Assert.Equal(expected, account.IsTestUser);
        Assert.Equal(GatewayHarness.TestAuthorization, Assert.Single(handler.Requests).Headers["Authorization"]);
    }

    /// <summary>An account answer without tags is not a test user.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task ReadAccountAsync_IsNotATestUser_WhenTheAnswerHasNoTags()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(HttpMethod.Get, MercadoPagoSamples.AccountPath, HttpStatusCode.OK, "{\"id\":1}");

        var account = await CreateClient(handler).ReadAccountAsync(CancellationToken.None);

        Assert.False(account.IsTestUser);
    }

    /// <summary>A refund list reads the id, the status and the amount of each refund.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task FindRefundsAsync_ReadsEachRefund()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(
            HttpMethod.Get,
            MercadoPagoSamples.RefundsPath,
            HttpStatusCode.OK,
            MercadoPagoSamples.RefundList(
                MercadoPagoSamples.RefundEntry("11", "approved", "4.00"),
                MercadoPagoSamples.RefundEntry("12", "Rejected", "2.50")));

        var refunds = await CreateClient(handler)
            .FindRefundsAsync(MercadoPagoSamples.PaymentId, CancellationToken.None);

        Assert.Equal("11", refunds[0].Id);
        Assert.Equal(MercadoPagoRefundStatus.Approved, refunds[0].State);
        Assert.Equal(4.00m, refunds[0].Amount);
        Assert.Equal(MercadoPagoRefundStatus.Unknown, refunds[1].State);
        Assert.Equal(2.50m, refunds[1].Amount);
    }

    /// <summary>A refund call carries the idempotency key and the exact amount.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreateRefundAsync_SendsTheIdempotencyKeyAndReadsTheRefund()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(
            HttpMethod.Post, MercadoPagoSamples.RefundsPath, HttpStatusCode.Created, MercadoPagoSamples.Refund());

        var refund = await CreateClient(handler).CreateRefundAsync(
            MercadoPagoSamples.PaymentId, Pesos, 400, "key-1", CancellationToken.None);

        var sent = Assert.Single(handler.Requests);
        Assert.Equal("key-1", sent.Headers[MercadoPagoSamples.IdempotencyHeader]);
        Assert.Equal("application/json; charset=utf-8", sent.Headers["Content-Type"]);
        Assert.Equal(MercadoPagoSamples.RefundId, refund.Id);
        Assert.True(refund.IsAccepted());
    }

    /// <summary>
    /// An id with path or query characters is escaped and cannot change the path or the query it is put in.
    /// </summary>
    [Fact]
    public void Endpoints_EscapeTheIdInThePathAndTheQuery()
    {
        Assert.Equal("/v1/payments/1%2F..%2F2/refunds", MercadoPagoEndpoints.RefundsOf("1/../2"));
        Assert.StartsWith(
            "/v1/payments/search?external_reference=a%20b%26c%3Dd&",
            MercadoPagoEndpoints.PaymentsOf("a b&c=d"),
            StringComparison.Ordinal);
        Assert.Equal(
            "/checkout/preferences/search?external_reference=a%20b%26c%3Dd&limit=50",
            MercadoPagoEndpoints.PreferencesOf("a b&c=d"));
    }

    /// <summary>
    /// A failure carries the operation, the status, the error code and the request id, and nothing from the body, and
    /// the warning it writes says the same.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Failure_CarriesOnlyTheStatusTheCodeAndTheRequestId()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(
            HttpMethod.Get,
            MercadoPagoSamples.SearchPath,
            HttpStatusCode.BadRequest,
            MercadoPagoSamples.Error(),
            "req-9");
        var logger = new CapturingLogger<MercadoPagoApiClient>();

        var ex = await Assert.ThrowsAsync<MercadoPagoApiException>(
            () => CreateClient(handler, logger)
                .FindPaymentsAsync(MercadoPagoSamples.OrderReference, CancellationToken.None));

        Assert.Equal("Mercado Pago search payments failed: HTTP 400 bad_request (request id req-9).", ex.Message);
        Assert.Equal(MercadoPagoFailureKind.Rejected, ex.Kind);
        Assert.DoesNotContain(GatewayHarness.TestToken, ex.ToString(), StringComparison.Ordinal);
        Assert.Equal(
            "Mercado Pago search payments answered HTTP 400 bad_request (request id req-9)",
            logger.SingleMessage(LogLevel.Warning));
    }

    /// <summary>
    /// An error code that is not a short identifier is dropped from the exception and from the warning: a long text, a
    /// code with a line break that could forge a log line, one with a space or a non ASCII letter.
    /// </summary>
    /// <param name="code">The error code as it is written inside the JSON text.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("bad\\nINFO forged")]
    [InlineData("bad\\r\\nINFO forged")]
    [InlineData("bad code")]
    [InlineData("caf\\u00e9")]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    public async Task Failure_DropsAnErrorCodeThatIsNotAShortIdentifier(string code)
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(
            HttpMethod.Get, MercadoPagoSamples.SearchPath, HttpStatusCode.BadRequest, MercadoPagoSamples.Error(code));
        var logger = new CapturingLogger<MercadoPagoApiClient>();

        var ex = await Assert.ThrowsAsync<MercadoPagoApiException>(
            () => CreateClient(handler, logger)
                .FindPaymentsAsync(MercadoPagoSamples.OrderReference, CancellationToken.None));

        Assert.Null(ex.ErrorCode);
        Assert.Equal("Mercado Pago search payments failed: HTTP 400.", ex.Message);
        Assert.Equal(
            "Mercado Pago search payments answered HTTP 400 (null) (request id (null))",
            logger.SingleMessage(LogLevel.Warning));
    }

    /// <summary>The longest error code, 64 characters, is kept.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Failure_KeepsAnErrorCodeOfExactlyTheLimit()
    {
        var code = new string('a', MercadoPagoText.MaxIdentifierLength);
        var handler = new FakeHttpMessageHandler();
        handler.Reply(
            HttpMethod.Get, MercadoPagoSamples.SearchPath, HttpStatusCode.BadRequest, MercadoPagoSamples.Error(code));

        var ex = await Assert.ThrowsAsync<MercadoPagoApiException>(
            () => CreateClient(handler).FindPaymentsAsync(MercadoPagoSamples.OrderReference, CancellationToken.None));

        Assert.Equal(code, ex.ErrorCode);
    }

    /// <summary>A request id that is not a short identifier is dropped from the exception and the warning.</summary>
    /// <param name="requestId">The value of the <c>X-Request-Id</c> header.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("req 9 INFO forged")]
    [InlineData("<script>")]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    public async Task Failure_DropsARequestIdThatIsNotAShortIdentifier(string requestId)
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(
            HttpMethod.Get,
            MercadoPagoSamples.SearchPath,
            HttpStatusCode.BadRequest,
            MercadoPagoSamples.Error(),
            requestId);
        var logger = new CapturingLogger<MercadoPagoApiClient>();

        var ex = await Assert.ThrowsAsync<MercadoPagoApiException>(
            () => CreateClient(handler, logger)
                .FindPaymentsAsync(MercadoPagoSamples.OrderReference, CancellationToken.None));

        Assert.Null(ex.RequestId);
        Assert.Equal("Mercado Pago search payments failed: HTTP 400 bad_request.", ex.Message);
        Assert.Equal(
            "Mercado Pago search payments answered HTTP 400 bad_request (request id (null))",
            logger.SingleMessage(LogLevel.Warning));
    }

    /// <summary>An error page that is not JSON is reported by its status alone.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Failure_WithAnHtmlBody_IsReportedByItsStatus()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(
            HttpMethod.Get, MercadoPagoSamples.SearchPath, HttpStatusCode.BadGateway, "<html>bad gateway</html>");

        var ex = await Assert.ThrowsAsync<MercadoPagoApiException>(
            () => CreateClient(handler).FindPaymentsAsync(MercadoPagoSamples.OrderReference, CancellationToken.None));

        Assert.Equal("Mercado Pago search payments failed: HTTP 502.", ex.Message);
        Assert.Equal(MercadoPagoFailureKind.Unavailable, ex.Kind);
        Assert.Null(ex.ErrorCode);
        Assert.Null(ex.RequestId);
    }

    /// <summary>Each failure status falls in the kind that says whether asking again can help.</summary>
    /// <param name="status">The HTTP status.</param>
    /// <param name="kind">The name of the expected kind.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(400, "Rejected")]
    [InlineData(401, "Unauthorized")]
    [InlineData(403, "Unauthorized")]
    [InlineData(404, "Rejected")]
    [InlineData(409, "Rejected")]
    [InlineData(429, "RateLimited")]
    [InlineData(500, "Unavailable")]
    [InlineData(502, "Unavailable")]
    [InlineData(503, "Unavailable")]
    public async Task Failure_SortsTheStatusIntoAKind(int status, string kind)
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(
            HttpMethod.Get, MercadoPagoSamples.SearchPath, (HttpStatusCode)status, MercadoPagoSamples.Error());

        var ex = await Assert.ThrowsAsync<MercadoPagoApiException>(
            () => CreateClient(handler).FindPaymentsAsync(MercadoPagoSamples.OrderReference, CancellationToken.None));

        Assert.Equal(Enum.Parse<MercadoPagoFailureKind>(kind), ex.Kind);
    }

    /// <summary>
    /// A transport failure carries no inner exception, so the text of the exception that broke is nowhere in the full
    /// exception text, and the warning names only its type.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Transport_KeepsTheTextOfTheBrokenExceptionOut()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Fail(
            HttpMethod.Get,
            MercadoPagoSamples.SearchPath,
            new HttpRequestException("https://api.example/?token=SECRET"));
        var logger = new CapturingLogger<MercadoPagoApiClient>();

        var ex = await Assert.ThrowsAsync<MercadoPagoApiException>(
            () => CreateClient(handler, logger)
                .FindPaymentsAsync(MercadoPagoSamples.OrderReference, CancellationToken.None));

        Assert.Equal(MercadoPagoFailureKind.Transport, ex.Kind);
        Assert.Null(ex.InnerException);
        Assert.DoesNotContain("SECRET", ex.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("SECRET", logger.SingleMessage(LogLevel.Warning), StringComparison.Ordinal);
    }

    /// <summary>An answer that is not JSON carries no inner exception either.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task UnexpectedAnswer_CarriesNoInnerException()
    {
        var handler = SearchAnswering("<html>maintenance</html>");

        var ex = await Assert.ThrowsAsync<MercadoPagoApiException>(
            () => CreateClient(handler).FindPaymentsAsync(MercadoPagoSamples.OrderReference, CancellationToken.None));

        Assert.Equal(MercadoPagoFailureKind.UnexpectedAnswer, ex.Kind);
        Assert.Null(ex.InnerException);
    }

    /// <summary>Every kind of failure has its own message and none of them shows more than the operation.</summary>
    /// <param name="kind">The name of the kind.</param>
    /// <param name="status">The HTTP status, or zero for none.</param>
    /// <param name="expected">The expected message.</param>
    [Theory]
    [InlineData("Transport", 0, "Mercado Pago create refund failed: no usable response.")]
    [InlineData("Unauthorized", 401, "Mercado Pago create refund failed: HTTP 401.")]
    [InlineData("RateLimited", 429, "Mercado Pago create refund failed: HTTP 429.")]
    [InlineData("Unavailable", 503, "Mercado Pago create refund failed: HTTP 503.")]
    [InlineData("Rejected", 400, "Mercado Pago create refund failed: HTTP 400.")]
    [InlineData("UnexpectedAnswer", 0, "Mercado Pago create refund failed: unexpected answer.")]
    [InlineData("IncompleteList", 0, "Mercado Pago create refund failed: the result list is incomplete.")]
    [InlineData("RefundNotDone", 0, "Mercado Pago create refund failed: the refund was not made.")]
    [InlineData("RefundUnidentified", 0, "Mercado Pago create refund failed: the earlier refund cannot be identified.")]
    public void Exception_DescribesEachKindOfFailure(string kind, int status, string expected)
    {
        HttpStatusCode? httpStatus = status == 0 ? null : (HttpStatusCode)status;

        var ex = new MercadoPagoApiException(
            MercadoPagoOperations.CreateRefund, Enum.Parse<MercadoPagoFailureKind>(kind), httpStatus);

        Assert.Equal(expected, ex.Message);
    }

    /// <summary>A kind that is not defined is refused, not described as an unknown failure.</summary>
    [Fact]
    public void Exception_RefusesAKindThatIsNotDefined()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new MercadoPagoApiException(MercadoPagoOperations.CreateRefund, (MercadoPagoFailureKind)0));
    }

    /// <summary>A client cannot be built without a token.</summary>
    /// <param name="token">The token.</param>
    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void Constructor_RefusesABlankToken(string token)
    {
        Assert.Throws<ArgumentException>(() => new MercadoPagoApiClient(new HttpClient(), token, NullLogger.Instance));
    }
}
