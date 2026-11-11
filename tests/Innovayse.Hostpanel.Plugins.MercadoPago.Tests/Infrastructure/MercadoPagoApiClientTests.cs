using System.Net;
using Innovayse.Hostpanel.Plugins.MercadoPago.Domain;
using Innovayse.Hostpanel.Plugins.MercadoPago.Domain.Enums;
using Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure;
using Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure.Exceptions;
using Innovayse.Hostpanel.Plugins.MercadoPago.Tests.Support;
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
    /// <returns>The client.</returns>
    private static MercadoPagoApiClient CreateClient(FakeHttpMessageHandler handler)
    {
        return new MercadoPagoApiClient(new HttpClient(handler), GatewayHarness.TestToken, NullLogger.Instance);
    }

    /// <summary>A search carries the token as a bearer token and asks for JSON, with no idempotency key.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task FindPaymentsAsync_AuthenticatesWithTheBearerToken()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(HttpMethod.Get, MercadoPagoSamples.SearchPath, HttpStatusCode.OK, MercadoPagoSamples.Search());

        await CreateClient(handler).FindPaymentsAsync(MercadoPagoSamples.OrderReference, CancellationToken.None);

        var sent = Assert.Single(handler.Requests);
        Assert.Equal("Bearer " + GatewayHarness.TestToken, sent.Headers["Authorization"]);
        Assert.Equal("application/json", sent.Headers["Accept"]);
        Assert.False(sent.Headers.ContainsKey("X-Idempotency-Key"));
        Assert.Equal("api.mercadopago.com", sent.Host);
    }

    /// <summary>
    /// A search reads the id, the status, the reference, the currency, the amounts and the mode of a payment.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task FindPaymentsAsync_ReadsAPayment()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(
            HttpMethod.Get,
            MercadoPagoSamples.SearchPath,
            HttpStatusCode.OK,
            MercadoPagoSamples.Search(MercadoPagoSamples.Payment(amount: "10.5", refunded: "2.25", liveMode: "true")));

        var client = CreateClient(handler);

        var payments = await client.FindPaymentsAsync(MercadoPagoSamples.OrderReference, CancellationToken.None);

        var payment = Assert.Single(payments);
        Assert.Equal(MercadoPagoSamples.PaymentId, payment.Id);
        Assert.Equal("approved", payment.Status);
        Assert.Equal(MercadoPagoSamples.OrderReference, payment.ExternalReference);
        Assert.Equal("ARS", payment.CurrencyCode);
        Assert.Equal(10.5m, payment.Amount);
        Assert.Equal(2.25m, payment.RefundedAmount);
        Assert.True(payment.LiveMode);
    }

    /// <summary>
    /// An id written as text is read as it is, and an id that is neither a whole number nor text is unknown.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task FindPaymentsAsync_ReadsAnIdWrittenAsTextAndRefusesOtherIds()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(
            HttpMethod.Get,
            MercadoPagoSamples.SearchPath,
            HttpStatusCode.OK,
            MercadoPagoSamples.Search(
                MercadoPagoSamples.Payment(id: "\"abc\""),
                MercadoPagoSamples.Payment(id: "true"),
                MercadoPagoSamples.Payment(id: "99999999999999999999")));

        var client = CreateClient(handler);

        var payments = await client.FindPaymentsAsync(MercadoPagoSamples.OrderReference, CancellationToken.None);

        Assert.Equal(new string?[] { "abc", null, null }, payments.Select(p => p.Id).ToArray());
    }

    /// <summary>
    /// An amount that does not fit a decimal makes that amount unknown and not the whole answer unreadable.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task FindPaymentsAsync_ReadsAnAmountThatDoesNotFitAsUnknown()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(
            HttpMethod.Get,
            MercadoPagoSamples.SearchPath,
            HttpStatusCode.OK,
            MercadoPagoSamples.Search(MercadoPagoSamples.Payment(amount: "1E+30", refunded: "\"x\"")));

        var client = CreateClient(handler);

        var payments = await client.FindPaymentsAsync(MercadoPagoSamples.OrderReference, CancellationToken.None);

        var payment = Assert.Single(payments);
        Assert.Null(payment.Amount);
        Assert.Null(payment.RefundedAmount);
    }

    /// <summary>A search answer that states no total is read as it is.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task FindPaymentsAsync_AcceptsAnAnswerWithoutPaging()
    {
        var handler = new FakeHttpMessageHandler();
        var body = "{\"results\":[" + MercadoPagoSamples.Payment() + "]}";
        handler.Reply(HttpMethod.Get, MercadoPagoSamples.SearchPath, HttpStatusCode.OK, body);

        var client = CreateClient(handler);

        var payments = await client.FindPaymentsAsync(MercadoPagoSamples.OrderReference, CancellationToken.None);

        Assert.Single(payments);
    }

    /// <summary>A search answer with no result list is an empty list.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task FindPaymentsAsync_ReadsAMissingResultListAsEmpty()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(HttpMethod.Get, MercadoPagoSamples.SearchPath, HttpStatusCode.OK, "{\"paging\":{\"total\":0}}");

        var client = CreateClient(handler);

        var payments = await client.FindPaymentsAsync(MercadoPagoSamples.OrderReference, CancellationToken.None);

        Assert.Empty(payments);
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
        Assert.Equal("key-1", sent.Headers["X-Idempotency-Key"]);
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
    }

    /// <summary>
    /// A failure carries the operation, the status, the error code and the request id, and nothing from the body.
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

        var ex = await Assert.ThrowsAsync<MercadoPagoApiException>(
            () => CreateClient(handler).FindPaymentsAsync(MercadoPagoSamples.OrderReference, CancellationToken.None));

        Assert.Equal("Mercado Pago search payments failed: HTTP 400 bad_request (request id req-9).", ex.Message);
        Assert.Equal(MercadoPagoFailureKind.Refused, ex.Kind);
        Assert.DoesNotContain(GatewayHarness.TestToken, ex.ToString(), StringComparison.Ordinal);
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
        Assert.Null(ex.ErrorCode);
        Assert.Null(ex.RequestId);
    }

    /// <summary>Every kind of failure has its own message and none of them shows more than the operation.</summary>
    [Fact]
    public void Exception_DescribesEachKindOfFailure()
    {
        var operation = MercadoPagoOperations.CreateRefund;

        Assert.Equal(
            "Mercado Pago create refund failed: no usable response.",
            new MercadoPagoApiException(operation, MercadoPagoFailureKind.Transport).Message);
        Assert.Equal(
            "Mercado Pago create refund failed: unexpected answer.",
            new MercadoPagoApiException(operation, MercadoPagoFailureKind.UnexpectedAnswer).Message);
        Assert.Equal(
            "Mercado Pago create refund failed: the payment list is incomplete.",
            new MercadoPagoApiException(operation, MercadoPagoFailureKind.IncompletePaymentList).Message);
        Assert.Equal(
            "Mercado Pago create refund failed: the refund was not made.",
            new MercadoPagoApiException(operation, MercadoPagoFailureKind.RefundNotDone).Message);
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
