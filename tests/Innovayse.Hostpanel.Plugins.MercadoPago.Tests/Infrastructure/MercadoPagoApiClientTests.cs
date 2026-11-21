using System.Net;
using Hostpanel.Sdk.Plugins.Http;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.MercadoPago.Domain;
using Innovayse.Hostpanel.Plugins.MercadoPago.Domain.Enums;
using Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure;
using Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure.Exceptions;
using Innovayse.Hostpanel.Plugins.MercadoPago.Tests.Support;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Tests.Infrastructure;

/// <summary>
/// The low-level client: authentication, paths, headers, what is read from an answer and what failures reveal.
/// </summary>
public sealed class MercadoPagoApiClientTests
{
    /// <summary>The currency the refund calls are made in.</summary>
    private static readonly MercadoPagoCurrency Pesos = new("ARS", "032");

    /// <summary>Builds a client against a fake Mercado Pago.</summary>
    /// <param name="handler">The fake Mercado Pago.</param>
    /// <param name="logger">The logger the client writes to; none for one that forgets.</param>
    /// <param name="time">The clock that runs the timeout; none for one that stands still.</param>
    /// <returns>The client.</returns>
    private static MercadoPagoApiClient CreateClient(
        FakeHttpMessageHandler handler,
        ILogger? logger = null,
        TimeProvider? time = null)
    {
        return new MercadoPagoApiClient(
            new HttpClient(handler),
            GatewayHarness.TestToken,
            logger ?? NullLogger.Instance,
            new PluginHttp(time ?? new FakeTimeProvider(MercadoPagoSamples.Instant)));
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

    /// <summary>
    /// Reading one payment asks for that payment by its id with the bearer token and reads the same members a search
    /// result has.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetPaymentAsync_ReadsThePaymentOfTheId()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(
            HttpMethod.Get,
            MercadoPagoSamples.PaymentPath,
            HttpStatusCode.OK,
            MercadoPagoSamples.Payment(amount: "10.5", refunded: "2.25"));

        var payment = await CreateClient(handler).GetPaymentAsync(MercadoPagoSamples.PaymentId, CancellationToken.None);

        var sent = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, sent.Method);
        Assert.Equal(GatewayHarness.TestAuthorization, sent.Headers["Authorization"]);
        Assert.Equal(MercadoPagoSamples.PaymentId, payment.Id);
        Assert.Equal(MercadoPagoPaymentStatus.Approved, payment.State);
        Assert.Equal(MercadoPagoSamples.OrderReference, payment.ExternalReference);
        Assert.Equal(10.5m, payment.Amount);
        Assert.Equal(2.25m, payment.RefundedAmount);
    }

    /// <summary>A refusal or an answer that is not a payment is raised, never read as a payment.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetPaymentAsync_RaisesARefusalAndAnAnswerThatIsNotAPayment()
    {
        var refused = new FakeHttpMessageHandler();
        refused.Reply(HttpMethod.Get, MercadoPagoSamples.PaymentPath, HttpStatusCode.NotFound, MercadoPagoSamples.Error());
        var notJson = new FakeHttpMessageHandler();
        notJson.Reply(HttpMethod.Get, MercadoPagoSamples.PaymentPath, HttpStatusCode.OK, "null");

        var refusal = await Assert.ThrowsAsync<MercadoPagoApiException>(
            () => CreateClient(refused).GetPaymentAsync(MercadoPagoSamples.PaymentId, CancellationToken.None));
        var unexpected = await Assert.ThrowsAsync<MercadoPagoApiException>(
            () => CreateClient(notJson).GetPaymentAsync(MercadoPagoSamples.PaymentId, CancellationToken.None));

        Assert.Equal(MercadoPagoFailureKind.Rejected, refusal.Kind);
        Assert.Equal(MercadoPagoFailureKind.UnexpectedAnswer, unexpected.Kind);
    }

    /// <summary>The status word is read once, exactly: another spelling is an unknown state.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task FindPaymentsAsync_ReadsTheStatusWordExactly()
    {
        var handler = SearchAnswering(
            MercadoPagoSamples.Search(
                MercadoPagoSamples.Payment("in_process"),
                MercadoPagoSamples.Payment("In_Process", id: "1")));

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
        Assert.True(preferences[0].HasExpired(MercadoPagoSamples.Instant, TimeSpan.FromHours(1)));
        Assert.False(preferences[1].HasExpired(MercadoPagoSamples.Instant, TimeSpan.FromHours(1)));
        Assert.Equal("100-abc", preferences[0].Id);
    }

    /// <summary>
    /// The preference search states its total at the top level, not in a paging block: an answer without it, or with
    /// the total only where the payment search puts it, cannot be proven complete and is raised.
    /// </summary>
    /// <param name="body">The body of the answer.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("{\"elements\":[]}")]
    [InlineData("{\"total\":null,\"elements\":[]}")]
    [InlineData("{\"paging\":{\"total\":0},\"elements\":[]}")]
    public async Task FindPreferencesAsync_RaisesAnAnswerWithoutATopLevelTotal(string body)
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(HttpMethod.Get, MercadoPagoSamples.PreferenceSearchPath, HttpStatusCode.OK, body);

        var ex = await Assert.ThrowsAsync<MercadoPagoApiException>(
            () => CreateClient(handler)
                .FindPreferencesAsync(MercadoPagoSamples.OrderReference, CancellationToken.None));

        Assert.Equal(MercadoPagoFailureKind.IncompleteList, ex.Kind);
        Assert.Equal("Mercado Pago search preferences failed: the result list is incomplete.", ex.Message);
    }

    /// <summary>A preference search whose total is larger than the elements it holds is raised.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task FindPreferencesAsync_RaisesAPageSmallerThanItsTotal()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(
            HttpMethod.Get,
            MercadoPagoSamples.PreferenceSearchPath,
            HttpStatusCode.OK,
            "{\"total\":2,\"next_offset\":1,\"elements\":[" + MercadoPagoSamples.PreferenceEntry(null) + "]}");

        var ex = await Assert.ThrowsAsync<MercadoPagoApiException>(
            () => CreateClient(handler)
                .FindPreferencesAsync(MercadoPagoSamples.OrderReference, CancellationToken.None));

        Assert.Equal(MercadoPagoFailureKind.IncompleteList, ex.Kind);
    }

    /// <summary>A preference search with a total of zero and no elements is an empty list.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task FindPreferencesAsync_ReadsAMissingElementListAsEmpty_WhenTheTotalIsZero()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(HttpMethod.Get, MercadoPagoSamples.PreferenceSearchPath, HttpStatusCode.OK, "{\"total\":0}");

        var preferences = await CreateClient(handler)
            .FindPreferencesAsync(MercadoPagoSamples.OrderReference, CancellationToken.None);

        Assert.Empty(preferences);
    }

    /// <summary>The payment search keeps its total in the paging block: a top level total does not count.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task FindPaymentsAsync_RaisesATopLevelTotal_InPlaceOfThePagingBlock()
    {
        var handler = SearchAnswering("{\"total\":0,\"results\":[]}");

        var ex = await Assert.ThrowsAsync<MercadoPagoApiException>(
            () => CreateClient(handler).FindPaymentsAsync(MercadoPagoSamples.OrderReference, CancellationToken.None));

        Assert.Equal(MercadoPagoFailureKind.IncompleteList, ex.Kind);
    }

    /// <summary>
    /// A property name is matched with its case: a name in another case reads as a missing member, here the whole
    /// paging block, so the answer is raised as incomplete and not read as the member the plugin looks for.
    /// </summary>
    /// <param name="body">The body of the answer.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("{\"Paging\":{\"total\":0},\"results\":[]}")]
    [InlineData("{\"paging\":{\"Total\":0},\"results\":[]}")]
    [InlineData("{\"PAGING\":{\"TOTAL\":1},\"RESULTS\":[]}")]
    public async Task FindPaymentsAsync_ReadsAPropertyNameInAnotherCaseAsMissing(string body)
    {
        var handler = SearchAnswering(body);

        var ex = await Assert.ThrowsAsync<MercadoPagoApiException>(
            () => CreateClient(handler).FindPaymentsAsync(MercadoPagoSamples.OrderReference, CancellationToken.None));

        Assert.Equal(MercadoPagoFailureKind.IncompleteList, ex.Kind);
    }

    /// <summary>A payment member in another case is missing too: the status reads as unknown, not approved.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task FindPaymentsAsync_ReadsAMemberInAnotherCaseAsMissing_ForAPayment()
    {
        var handler = SearchAnswering(
            "{\"paging\":{\"total\":1},\"results\":[{\"Id\":1,\"Status\":\"approved\",\"live_mode\":true}]}");

        var payments = await CreateClient(handler)
            .FindPaymentsAsync(MercadoPagoSamples.OrderReference, CancellationToken.None);

        var payment = Assert.Single(payments);
        Assert.Null(payment.Id);
        Assert.Null(payment.Status);
        Assert.Equal(MercadoPagoPaymentStatus.Unknown, payment.State);
        Assert.True(payment.LiveMode);
    }

    /// <summary>An entry of a list that is empty is not skipped: the answer is not the one the call promises.</summary>
    /// <param name="body">The body of the payment search answer.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("{\"paging\":{\"total\":1},\"results\":[null]}")]
    [InlineData("{\"paging\":{\"total\":2},\"results\":[null,{\"id\":1}]}")]
    public async Task FindPaymentsAsync_RaisesAnEmptyEntry(string body)
    {
        var handler = SearchAnswering(body);

        var ex = await Assert.ThrowsAsync<MercadoPagoApiException>(
            () => CreateClient(handler).FindPaymentsAsync(MercadoPagoSamples.OrderReference, CancellationToken.None));

        Assert.Equal(MercadoPagoFailureKind.UnexpectedAnswer, ex.Kind);
    }

    /// <summary>An empty entry among the preferences is raised too.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task FindPreferencesAsync_RaisesAnEmptyEntry()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(
            HttpMethod.Get,
            MercadoPagoSamples.PreferenceSearchPath,
            HttpStatusCode.OK,
            "{\"total\":1,\"elements\":[null]}");

        var ex = await Assert.ThrowsAsync<MercadoPagoApiException>(
            () => CreateClient(handler)
                .FindPreferencesAsync(MercadoPagoSamples.OrderReference, CancellationToken.None));

        Assert.Equal(MercadoPagoFailureKind.UnexpectedAnswer, ex.Kind);
    }

    /// <summary>An empty entry among the refunds is raised, and an answer that is not a list is raised.</summary>
    /// <param name="body">The body of the refund list answer.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("[null]")]
    [InlineData("[{\"id\":1,\"amount\":4,\"status\":\"approved\"},null]")]
    [InlineData("{\"id\":1,\"amount\":4,\"status\":\"approved\"}")]
    public async Task FindRefundsAsync_RaisesAnEmptyEntryAndAnAnswerThatIsNotAList(string body)
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(HttpMethod.Get, MercadoPagoSamples.RefundsPath, HttpStatusCode.OK, body);

        var ex = await Assert.ThrowsAsync<MercadoPagoApiException>(
            () => CreateClient(handler).FindRefundsAsync(MercadoPagoSamples.PaymentId, CancellationToken.None));

        Assert.Equal(MercadoPagoFailureKind.UnexpectedAnswer, ex.Kind);
    }

    /// <summary>A name in another case is missing in an account too: its tags are not read.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task ReadAccountAsync_ReadsTheTagsInAnotherCaseAsMissing()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(
            HttpMethod.Get,
            MercadoPagoSamples.AccountPath,
            HttpStatusCode.OK,
            "{\"id\":1,\"Tags\":[\"test_user\"]}");

        var account = await CreateClient(handler).ReadAccountAsync(CancellationToken.None);

        Assert.False(account.IsTestUser);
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
            HttpMethod.Post,
            MercadoPagoSamples.RefundsPath,
            HttpStatusCode.Created,
            MercadoPagoSamples.Refund());

        var refund = await CreateClient(handler).CreateRefundAsync(
            MercadoPagoSamples.PaymentId,
            Pesos,
            400,
            "key-1",
            CancellationToken.None);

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
        Assert.Equal("/v1/payments/1%2F..%2F2", MercadoPagoEndpoints.PaymentOf("1/../2"));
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
            HttpMethod.Get,
            MercadoPagoSamples.SearchPath,
            HttpStatusCode.BadRequest,
            MercadoPagoSamples.Error(code));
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
            HttpMethod.Get,
            MercadoPagoSamples.SearchPath,
            HttpStatusCode.BadRequest,
            MercadoPagoSamples.Error(code));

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
            HttpMethod.Get,
            MercadoPagoSamples.SearchPath,
            HttpStatusCode.BadGateway,
            "<html>bad gateway</html>");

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
            HttpMethod.Get,
            MercadoPagoSamples.SearchPath,
            (HttpStatusCode)status,
            MercadoPagoSamples.Error());

        var ex = await Assert.ThrowsAsync<MercadoPagoApiException>(
            () => CreateClient(handler).FindPaymentsAsync(MercadoPagoSamples.OrderReference, CancellationToken.None));

        Assert.Equal(Enum.Parse<MercadoPagoFailureKind>(kind), ex.Kind);
    }

    /// <summary>
    /// A transport failure carries no inner exception, so the text of the exception that broke is nowhere in the full
    /// exception text, and the warning names none of it.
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
            MercadoPagoOperations.CreateRefund,
            Enum.Parse<MercadoPagoFailureKind>(kind),
            httpStatus);

        Assert.Equal(expected, ex.Message);
    }

    /// <summary>A kind that is not defined is refused, not described as an unknown failure.</summary>
    [Fact]
    public void Exception_RefusesAKindThatIsNotDefined()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new MercadoPagoApiException(MercadoPagoOperations.CreateRefund, (MercadoPagoFailureKind)0));
    }

    /// <summary>
    /// A call that gets no answer ends as a transport failure once the timeout has passed on the client's clock, and
    /// not a moment before.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Timeout_EndsAHangingCall_AsATransportFailure_OnTheInjectedClock()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Hang(HttpMethod.Get, MercadoPagoSamples.SearchPath);
        var clock = new FakeTimeProvider(MercadoPagoSamples.Instant);
        var logger = new CapturingLogger<MercadoPagoApiClient>();
        var call = CreateClient(handler, logger, clock)
            .FindPaymentsAsync(MercadoPagoSamples.OrderReference, CancellationToken.None);
        await handler.Hanging;

        clock.Advance(TimeSpan.FromSeconds(29));
        Assert.False(call.IsCompleted);
        clock.Advance(TimeSpan.FromSeconds(2));
        var ex = await Assert.ThrowsAsync<MercadoPagoApiException>(() => call);

        Assert.Equal(MercadoPagoFailureKind.Transport, ex.Kind);
        Assert.Equal("Mercado Pago search payments timed out", logger.SingleMessage(LogLevel.Warning));
    }

    /// <summary>A cancellation the caller asked for stays a cancellation and is never turned into a failure.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Cancellation_ByTheCaller_StaysACancellation()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Hang(HttpMethod.Get, MercadoPagoSamples.SearchPath);
        using var cancellation = new CancellationTokenSource();
        var call = CreateClient(handler).FindPaymentsAsync(MercadoPagoSamples.OrderReference, cancellation.Token);
        await handler.Hanging;

        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call);
    }

    /// <summary>
    /// An answer longer than the limit is refused, whether it announces its length or sends it with none, and it is
    /// never read as JSON.
    /// </summary>
    /// <param name="unsized">Whether the body is sent without a known length.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Answer_LongerThanTheLimit_IsAnUnexpectedAnswer(bool unsized)
    {
        var handler = new FakeHttpMessageHandler();
        var body = new string(' ', MercadoPagoApiClient.MaxResponseBytes + 1);
        if (unsized)
        {
            handler.ReplyUnsized(HttpMethod.Get, MercadoPagoSamples.SearchPath, HttpStatusCode.OK, body);
        }
        else
        {
            handler.Reply(HttpMethod.Get, MercadoPagoSamples.SearchPath, HttpStatusCode.OK, body);
        }

        var ex = await Assert.ThrowsAsync<MercadoPagoApiException>(
            () => CreateClient(handler).FindPaymentsAsync(MercadoPagoSamples.OrderReference, CancellationToken.None));

        Assert.Equal(MercadoPagoFailureKind.UnexpectedAnswer, ex.Kind);
        Assert.Equal("Mercado Pago search payments failed: unexpected answer.", ex.Message);
    }

    /// <summary>
    /// An answer that announces more than the limit is refused from its headers alone, whatever it holds: its body
    /// stream throws when read, so a client that dropped the length check would read it and fail this test with that
    /// exception instead of the refusal.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Answer_AnnouncingMoreThanTheLimit_IsRefusedWithoutReadingItsBody()
    {
        var handler = new FakeHttpMessageHandler();
        handler.ReplyUnreadable(
            HttpMethod.Get,
            MercadoPagoSamples.SearchPath,
            HttpStatusCode.OK,
            new InvalidOperationException("The body was read although its announced length is over the limit."),
            announcedLength: MercadoPagoApiClient.MaxResponseBytes + 1);

        var ex = await Assert.ThrowsAsync<MercadoPagoApiException>(
            () => CreateClient(handler).FindPaymentsAsync(MercadoPagoSamples.OrderReference, CancellationToken.None));

        Assert.Equal(MercadoPagoFailureKind.UnexpectedAnswer, ex.Kind);
        Assert.Equal("Mercado Pago search payments failed: unexpected answer.", ex.Message);
    }

    /// <summary>
    /// A failure answer longer than the limit is still a failure of its status: its body is dropped, so no error code
    /// is reported.
    /// </summary>
    /// <param name="unsized">Whether the body is sent without a known length.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Failure_WithABodyLongerThanTheLimit_IsReportedByItsStatus(bool unsized)
    {
        var handler = new FakeHttpMessageHandler();
        var body = new string('a', MercadoPagoApiClient.MaxResponseBytes + 1);
        if (unsized)
        {
            handler.ReplyUnsized(
                HttpMethod.Get,
                MercadoPagoSamples.SearchPath,
                HttpStatusCode.ServiceUnavailable,
                body);
        }
        else
        {
            handler.Reply(HttpMethod.Get, MercadoPagoSamples.SearchPath, HttpStatusCode.ServiceUnavailable, body);
        }

        var ex = await Assert.ThrowsAsync<MercadoPagoApiException>(
            () => CreateClient(handler).FindPaymentsAsync(MercadoPagoSamples.OrderReference, CancellationToken.None));

        Assert.Equal(MercadoPagoFailureKind.Unavailable, ex.Kind);
        Assert.Null(ex.ErrorCode);
    }

    /// <summary>
    /// An answer that finally came from anywhere but the API host over https, as after a redirect, is refused even
    /// when its body is what the call promises.
    /// </summary>
    /// <param name="servedFrom">The address the answer claims to come from.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("https://evil.example/v1/payments/search")]
    [InlineData("http://api.mercadopago.com/v1/payments/search")]
    [InlineData("https://api.mercadopago.com:8443/v1/payments/search")]
    [InlineData("https://api.mercadopago.com.evil.example/v1/payments/search")]
    [InlineData("https://www.mercadopago.com/v1/payments/search")]
    public async Task Answer_ServedFromAnotherAddress_IsAnUnexpectedAnswer(string servedFrom)
    {
        var handler = new FakeHttpMessageHandler();
        handler.ReplyServedFrom(HttpMethod.Get, MercadoPagoSamples.SearchPath, servedFrom, MercadoPagoSamples.Search());
        var logger = new CapturingLogger<MercadoPagoApiClient>();

        var ex = await Assert.ThrowsAsync<MercadoPagoApiException>(
            () => CreateClient(handler, logger)
                .FindPaymentsAsync(MercadoPagoSamples.OrderReference, CancellationToken.None));

        Assert.Equal(MercadoPagoFailureKind.UnexpectedAnswer, ex.Kind);
        Assert.DoesNotContain("evil", logger.SingleMessage(LogLevel.Warning), StringComparison.Ordinal);
    }

    /// <summary>
    /// The host of 3.7.0 or later does not follow redirects, so a redirect answer reaches the client as it is: it is a
    /// rejection by its status, and the client sends no second request to the address the answer names.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Redirect_AnAnswerThatNamesAnotherAddress_IsRejectedByItsStatusAndIsNotFollowed()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(HttpMethod.Get, MercadoPagoSamples.SearchPath, HttpStatusCode.Found, string.Empty);

        var ex = await Assert.ThrowsAsync<MercadoPagoApiException>(
            () => CreateClient(handler).FindPaymentsAsync(MercadoPagoSamples.OrderReference, CancellationToken.None));

        Assert.Equal(MercadoPagoFailureKind.Rejected, ex.Kind);
        Assert.Equal(HttpStatusCode.Found, ex.HttpStatus);
        Assert.Single(handler.Requests);
    }

    /// <summary>
    /// The client the host gives the plugin keeps the redirect rule of the plugin contract, which the plugin relies on
    /// when it takes a 3xx answer for a failure.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Redirect_TheClientOfTheHost_ReturnsTheRedirectAnswerAsItIs()
    {
        await PluginHttpContract.AssertRedirectIsNotFollowedAsync(
            () => new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }));
    }

    /// <summary>An answer that comes from the API host is accepted, in whatever case the host is written.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Answer_ServedFromTheApiHost_IsAccepted()
    {
        var handler = new FakeHttpMessageHandler();
        handler.ReplyServedFrom(
            HttpMethod.Get,
            MercadoPagoSamples.SearchPath,
            "https://API.MercadoPago.com/v1/payments/search",
            MercadoPagoSamples.Search());

        var payments = await CreateClient(handler)
            .FindPaymentsAsync(MercadoPagoSamples.OrderReference, CancellationToken.None);

        Assert.Empty(payments);
    }

    /// <summary>
    /// A connection that breaks while the body is read, after the answer began, is a transport failure with no inner
    /// exception, and neither the exception nor the warning shows the text of the exception that broke.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Transport_ABrokenStream_KeepsTheTextOfTheBrokenExceptionOut()
    {
        var handler = new FakeHttpMessageHandler();
        handler.ReplyUnreadable(
            HttpMethod.Get,
            MercadoPagoSamples.SearchPath,
            HttpStatusCode.OK,
            new IOException("connection reset SECRET"),
            announcedLength: 512);
        var logger = new CapturingLogger<MercadoPagoApiClient>();

        var ex = await Assert.ThrowsAsync<MercadoPagoApiException>(
            () => CreateClient(handler, logger)
                .FindPaymentsAsync(MercadoPagoSamples.OrderReference, CancellationToken.None));

        Assert.Equal(MercadoPagoFailureKind.Transport, ex.Kind);
        Assert.Null(ex.InnerException);
        Assert.DoesNotContain("SECRET", ex.ToString(), StringComparison.Ordinal);
        Assert.Equal(
            "Mercado Pago search payments could not reach Mercado Pago",
            logger.SingleMessage(LogLevel.Warning));
    }

    /// <summary>A preference is created with the typed body and the preference is read from the answer.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePreferenceAsync_SendsTheBodyAndReadsThePreference()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(
            HttpMethod.Post,
            MercadoPagoSamples.PreferencesPath,
            HttpStatusCode.Created,
            MercadoPagoSamples.Preference());
        var instruction = new PaymentInstruction("INV-1", 1050, "https://panel.example/i/1", "Hosting", null);

        var preference = await CreateClient(handler)
            .CreatePreferenceAsync(
                instruction,
                Pesos,
                MercadoPagoSamples.Instant,
                MercadoPagoSamples.DefaultCheckout,
                null,
                CancellationToken.None);

        var sent = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, sent.Method);
        Assert.Equal("application/json; charset=utf-8", sent.Headers["Content-Type"]);
        Assert.Equal(
            MercadoPagoRequests.CreatePreference(
                instruction, Pesos, MercadoPagoSamples.Instant, MercadoPagoSamples.DefaultCheckout),
            sent.Body);
        Assert.Equal("100-abc", preference.Id);
        Assert.Equal(MercadoPagoSamples.CheckoutUrl, preference.CheckoutUrl);
    }

    /// <summary>
    /// Ending a preference sends a PUT to the path of that preference with the expiry in the body, and reads the updated
    /// preference from the answer.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task EndPreferenceAsync_SendsThePutWithTheNewExpiry()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(
            HttpMethod.Put,
            MercadoPagoSamples.PreferenceOfPath,
            HttpStatusCode.OK,
            MercadoPagoSamples.Preference());

        await CreateClient(handler)
            .EndPreferenceAsync("100-abc", MercadoPagoSamples.Instant, CancellationToken.None);

        var sent = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Put, sent.Method);
        Assert.Equal(MercadoPagoSamples.PreferenceOfPath, sent.Path);
        Assert.Equal(MercadoPagoRequests.EndPreference(MercadoPagoSamples.Instant), sent.Body);
    }

    /// <summary>A refused end of a preference is raised as the failure kind of its status, never swallowed.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task EndPreferenceAsync_RaisesARefusal()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(
            HttpMethod.Put,
            MercadoPagoSamples.PreferenceOfPath,
            HttpStatusCode.BadRequest,
            MercadoPagoSamples.Error());

        var ex = await Assert.ThrowsAsync<MercadoPagoApiException>(
            () => CreateClient(handler).EndPreferenceAsync("100-abc", MercadoPagoSamples.Instant, CancellationToken.None));

        Assert.Equal(MercadoPagoFailureKind.Rejected, ex.Kind);
    }

    /// <summary>A success answer whose JSON is null is an unexpected answer, not an empty resource.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task ReadAccountAsync_RaisesAnAnswerThatIsJsonNull()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(HttpMethod.Get, MercadoPagoSamples.AccountPath, HttpStatusCode.OK, "null");

        var ex = await Assert.ThrowsAsync<MercadoPagoApiException>(
            () => CreateClient(handler).ReadAccountAsync(CancellationToken.None));

        Assert.Equal(MercadoPagoFailureKind.UnexpectedAnswer, ex.Kind);
    }

    /// <summary>A client cannot be built without a token.</summary>
    /// <param name="token">The token.</param>
    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void Constructor_RefusesABlankToken(string token)
    {
        Assert.Throws<ArgumentException>(
            () => new MercadoPagoApiClient(
                new HttpClient(), token, NullLogger.Instance, new PluginHttp(TimeProvider.System)));
    }
}
