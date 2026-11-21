using System.Net;
using System.Text.Json;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.MercadoPago.Domain.Enums;
using Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure.Exceptions;
using Innovayse.Hostpanel.Plugins.MercadoPago.Tests.Support;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Tests.Application;

/// <summary>Starting a payment: the preference that is sent, and the checkout address that comes back.</summary>
public sealed class MercadoPagoCreatePaymentTests
{
    /// <summary>The address the payer returns to.</summary>
    private const string ReturnUrl = "https://panel.example/invoices/1001";

    /// <summary>A payment of 10.50 pesos for the sample order.</summary>
    private static readonly PaymentInstruction Instruction =
        new(MercadoPagoSamples.OrderReference, 1050, ReturnUrl, "Hosting, one month", "en");

    /// <summary>
    /// A payment creates one preference and hands the host the order number and the Mercado Pago checkout address.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_CreatesAPreferenceAndReturnsTheCheckoutAddress()
    {
        var harness = new GatewayHarness().PreferenceCreated();

        var session = await harness.Gateway.CreatePaymentAsync(Instruction, CancellationToken.None);

        Assert.Equal(MercadoPagoSamples.OrderReference, session.GatewayOrderId);
        Assert.Equal(MercadoPagoSamples.CheckoutUrl, session.RedirectUrl);
        var sent = Assert.Single(harness.Handler.Requests);
        Assert.Equal(HttpMethod.Post, sent.Method);
        Assert.Equal("api.mercadopago.com", sent.Host);
        Assert.Equal(GatewayHarness.TestAuthorization, sent.Headers["Authorization"]);
        Assert.False(sent.Headers.ContainsKey(MercadoPagoSamples.IdempotencyHeader));
    }

    /// <summary>
    /// The notification address is sent only when the host gave its callback address and the webhook secret is saved,
    /// and a payment is created either way.
    /// </summary>
    /// <param name="withSecret">Whether the webhook secret is saved.</param>
    /// <param name="callbackBaseUrl">The callback address the host gave, or <see langword="null"/>.</param>
    /// <param name="expected">The notification address expected, or <see langword="null"/> for none.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(true, "https://panel.example/cb", "https://panel.example/cb/webhook")]
    [InlineData(true, null, null)]
    [InlineData(true, "http://panel.example/cb", null)]
    [InlineData(false, "https://panel.example/cb", null)]
    public async Task CreatePaymentAsync_SendsTheNotificationUrlOnlyWithTheCallbackAddressAndTheSecret(
        bool withSecret,
        string? callbackBaseUrl,
        string? expected)
    {
        var harness = GatewayHarness
            .With(MercadoPagoConfigKeys.WebhookSecret, withSecret ? WebhookCalls.Secret : null)
            .PreferenceCreated();

        var session = await harness.Gateway.CreatePaymentAsync(
            Instruction with { CallbackBaseUrl = callbackBaseUrl },
            CancellationToken.None);

        Assert.Equal(MercadoPagoSamples.CheckoutUrl, session.RedirectUrl);
        using var body = JsonDocument.Parse(harness.Handler.Requests.Single().Body);
        var sent = body.RootElement.TryGetProperty("notification_url", out var url) ? url.GetString() : null;
        Assert.Equal(expected, sent);
    }

    /// <summary>
    /// The payer details are sent to prefill the page, and none of them, the tax id included, reaches a log line or an
    /// exception message.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_SendsThePayerAndNeverLogsIt()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Post,
            MercadoPagoSamples.PreferencesPath,
            HttpStatusCode.BadRequest,
            MercadoPagoSamples.Error());
        var instruction = Instruction with
        {
            PayerEmail = "ana@payer.example",
            PayerName = "Ana Silva",
            BillingCountry = "BR",
            ClientTaxId = "19119119100",
        };

        var ex = await Assert.ThrowsAsync<MercadoPagoApiException>(
            () => harness.Gateway.CreatePaymentAsync(instruction, CancellationToken.None));

        var sent = harness.Handler.Requests.Single().Body;
        Assert.Contains("ana@payer.example", sent, StringComparison.Ordinal);
        Assert.Contains("19119119100", sent, StringComparison.Ordinal);
        var text = string.Join("\n", harness.Logger.Entries.Select(e => e.Message)) + ex;
        foreach (var personal in new[] { "ana@payer.example", "Ana Silva", "19119119100" })
        {
            Assert.DoesNotContain(personal, text, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// The preference carries one item for the exact amount as a decimal, the order number as the reference and the
    /// return address the payer comes back to.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_SendsTheItemTheReferenceAndTheReturnAddress()
    {
        var harness = new GatewayHarness().PreferenceCreated();

        await harness.Gateway.CreatePaymentAsync(Instruction, CancellationToken.None);

        using var body = JsonDocument.Parse(harness.Handler.Requests.Single().Body);
        var root = body.RootElement;
        var item = Assert.Single(root.GetProperty("items").EnumerateArray());
        Assert.Equal("Hosting, one month", item.GetProperty("title").GetString());
        Assert.Equal(1, item.GetProperty("quantity").GetInt32());
        Assert.Equal("ARS", item.GetProperty("currency_id").GetString());
        Assert.Equal(10.50m, item.GetProperty("unit_price").GetDecimal());
        Assert.Equal(MercadoPagoSamples.OrderReference, root.GetProperty("external_reference").GetString());
        Assert.Equal("approved", root.GetProperty("auto_return").GetString());
        var backUrls = root.GetProperty("back_urls");
        Assert.Equal(ReturnUrl, backUrls.GetProperty("success").GetString());
        Assert.Equal(ReturnUrl, backUrls.GetProperty("pending").GetString());
        Assert.Equal(ReturnUrl, backUrls.GetProperty("failure").GetString());
    }

    /// <summary>
    /// The checkout page expires seven days after it is made, dated by the clock, so an order nobody pays can end.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_GivesThePreferenceAnExpirySevenDaysAhead()
    {
        var harness = new GatewayHarness().PreferenceCreated();

        await harness.Gateway.CreatePaymentAsync(Instruction, CancellationToken.None);

        using var body = JsonDocument.Parse(harness.Handler.Requests.Single().Body);
        var root = body.RootElement;
        Assert.True(root.GetProperty("expires").GetBoolean());
        Assert.Equal("2026-11-12T10:00:00.000+00:00", root.GetProperty("expiration_date_from").GetString());
        Assert.Equal(MercadoPagoSamples.FutureExpiry, root.GetProperty("expiration_date_to").GetString());
    }

    /// <summary>Without a description the item is titled with the order number.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_TitlesTheItemWithTheOrderNumber_WhenThereIsNoDescription()
    {
        var harness = new GatewayHarness().PreferenceCreated();

        await harness.Gateway.CreatePaymentAsync(Instruction with { Description = " " }, CancellationToken.None);

        using var body = JsonDocument.Parse(harness.Handler.Requests.Single().Body);
        var item = body.RootElement.GetProperty("items")[0];
        Assert.Equal("Invoice INV-1001", item.GetProperty("title").GetString());
    }

    /// <summary>A description longer than the title limit is cut, not refused.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_CutsALongDescription()
    {
        var harness = new GatewayHarness().PreferenceCreated();

        await harness.Gateway.CreatePaymentAsync(
            Instruction with { Description = new string('x', 600) },
            CancellationToken.None);

        using var body = JsonDocument.Parse(harness.Handler.Requests.Single().Body);
        Assert.Equal(250, body.RootElement.GetProperty("items")[0].GetProperty("title").GetString()?.Length);
    }

    /// <summary>A currency with no decimals is charged as a whole number.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_ChargesWholeAmounts_InACurrencyWithoutDecimals()
    {
        var harness = GatewayHarness.With(MercadoPagoConfigKeys.Currency, "CLP").PreferenceCreated();

        await harness.Gateway.CreatePaymentAsync(Instruction with { AmountMinor = 1050 }, CancellationToken.None);

        using var body = JsonDocument.Parse(harness.Handler.Requests.Single().Body);
        var item = body.RootElement.GetProperty("items")[0];
        Assert.Equal("CLP", item.GetProperty("currency_id").GetString());
        Assert.Equal(1050m, item.GetProperty("unit_price").GetDecimal());
    }

    /// <summary>
    /// In live mode the production token authorises every call, and the account is read first: a live token must
    /// belong to an account that is not a test user.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_InLiveMode_UsesTheProductionToken_OfARealAccount()
    {
        var harness = GatewayHarness.With(MercadoPagoConfigKeys.Mode, "live").Account("seller").PreferenceCreated();

        await harness.Gateway.CreatePaymentAsync(Instruction, CancellationToken.None);

        Assert.Equal(
            new[] { MercadoPagoSamples.AccountPath, MercadoPagoSamples.PreferencesPath },
            harness.Handler.Requests.Select(r => r.Path).ToArray());
        harness.AssertEveryCallUsed(GatewayHarness.LiveAuthorization);
    }

    /// <summary>A checkout address that is not Mercado Pago's own is never handed to the host.</summary>
    /// <param name="address">The address Mercado Pago's answer names.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("https://evil.example/pay")]
    [InlineData("https://www.mercadopago.com.ar.evil.example/pay")]
    [InlineData("http://www.mercadopago.com.ar/pay")]
    [InlineData("https://user:secret@www.mercadopago.com.ar/pay")]
    [InlineData("")]
    public async Task CreatePaymentAsync_RefusesACheckoutAddressThatIsNotMercadoPagos(string address)
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Post,
            MercadoPagoSamples.PreferencesPath,
            HttpStatusCode.Created,
            MercadoPagoSamples.Preference(address));

        var ex = await Assert.ThrowsAsync<MercadoPagoApiException>(
            () => harness.Gateway.CreatePaymentAsync(Instruction, CancellationToken.None));

        Assert.Equal(MercadoPagoFailureKind.UnexpectedAnswer, ex.Kind);
    }

    /// <summary>An answer without a preference id is refused.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_RefusesAnAnswerWithoutAPreferenceId()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Post,
            MercadoPagoSamples.PreferencesPath,
            HttpStatusCode.Created,
            MercadoPagoSamples.Preference(id: "null"));

        var ex = await Assert.ThrowsAsync<MercadoPagoApiException>(
            () => harness.Gateway.CreatePaymentAsync(Instruction, CancellationToken.None));

        Assert.Equal(MercadoPagoFailureKind.UnexpectedAnswer, ex.Kind);
    }

    /// <summary>
    /// A return address that is not an absolute https address is refused before Mercado Pago is called.
    /// </summary>
    /// <param name="returnUrl">The return address.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("http://panel.example/invoices/1001")]
    [InlineData("/invoices/1001")]
    [InlineData("")]
    public async Task CreatePaymentAsync_RefusesAReturnAddressThatIsNotAbsoluteHttps(string returnUrl)
    {
        var harness = new GatewayHarness();

        var instruction = Instruction with { ReturnUrl = returnUrl };

        await Assert.ThrowsAsync<ArgumentException>(
            () => harness.Gateway.CreatePaymentAsync(instruction, CancellationToken.None));

        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>A blank order number is refused before Mercado Pago is called.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_RefusesABlankOrderNumber()
    {
        var harness = new GatewayHarness();

        await Assert.ThrowsAsync<ArgumentException>(
            () => harness.Gateway.CreatePaymentAsync(Instruction with { OrderNumber = " " }, CancellationToken.None));

        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>An amount that is not positive is refused before Mercado Pago is called.</summary>
    /// <param name="amountMinor">The amount in minor units.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task CreatePaymentAsync_RefusesAnAmountThatIsNotPositive(long amountMinor)
    {
        var harness = new GatewayHarness();
        var instruction = Instruction with { AmountMinor = amountMinor };

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => harness.Gateway.CreatePaymentAsync(instruction, CancellationToken.None));

        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>
    /// A refusal by Mercado Pago is raised with its status and code, and neither the token nor the vendor's message
    /// appears in the exception or in the one warning that is written.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_RaisesARefusal_WithoutLeakingTheTokenOrTheBody()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Post,
            MercadoPagoSamples.PreferencesPath,
            HttpStatusCode.Unauthorized,
            MercadoPagoSamples.Error("unauthorized"),
            "req-3");

        var ex = await Assert.ThrowsAsync<MercadoPagoApiException>(
            () => harness.Gateway.CreatePaymentAsync(Instruction, CancellationToken.None));

        Assert.Equal(MercadoPagoFailureKind.Unauthorized, ex.Kind);
        Assert.Equal(HttpStatusCode.Unauthorized, ex.HttpStatus);
        Assert.Equal("unauthorized", ex.ErrorCode);
        Assert.DoesNotContain(GatewayHarness.TestToken, ex.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("secret detail", ex.ToString(), StringComparison.Ordinal);
        var warning = harness.Logger.SingleMessage(LogLevel.Warning);
        Assert.Contains(
            "create preference answered HTTP 401 unauthorized (request id req-3)",
            warning,
            StringComparison.Ordinal);
        Assert.DoesNotContain(GatewayHarness.TestToken, warning, StringComparison.Ordinal);
        Assert.DoesNotContain("secret detail", warning, StringComparison.Ordinal);
    }

    /// <summary>
    /// An error code that is a long text, or holds a line break that could forge a log line, is dropped: neither the
    /// exception nor the warning carries it.
    /// </summary>
    /// <param name="code">The error code as it is written inside the JSON text.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("bad\\nINFO Mercado Pago forged line")]
    [InlineData("bad\\r\\nINFO")]
    [InlineData("bad request")]
    public async Task CreatePaymentAsync_DropsAnErrorCodeThatIsNotAShortIdentifier(string code)
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Post,
            MercadoPagoSamples.PreferencesPath,
            HttpStatusCode.BadRequest,
            MercadoPagoSamples.Error(code));

        var ex = await Assert.ThrowsAsync<MercadoPagoApiException>(
            () => harness.Gateway.CreatePaymentAsync(Instruction, CancellationToken.None));

        Assert.Null(ex.ErrorCode);
        Assert.Equal("Mercado Pago create preference failed: HTTP 400.", ex.Message);
        var warning = harness.Logger.SingleMessage(LogLevel.Warning);
        Assert.DoesNotContain("bad", warning, StringComparison.Ordinal);
        Assert.DoesNotContain("\n", warning, StringComparison.Ordinal);
    }

    /// <summary>An error code longer than 64 characters is dropped, not cut: it is not an identifier.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_DropsAnErrorCodeLongerThanTheLimit()
    {
        var code = new string('a', 65);
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Post,
            MercadoPagoSamples.PreferencesPath,
            HttpStatusCode.BadRequest,
            MercadoPagoSamples.Error(code));

        var ex = await Assert.ThrowsAsync<MercadoPagoApiException>(
            () => harness.Gateway.CreatePaymentAsync(Instruction, CancellationToken.None));

        Assert.Null(ex.ErrorCode);
        Assert.DoesNotContain(code, ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(code[..32], harness.Logger.SingleMessage(LogLevel.Warning), StringComparison.Ordinal);
    }

    /// <summary>
    /// A call whose token is already cancelled stays a cancellation and is not turned into a Mercado Pago failure.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_KeepsACancellationACancellation()
    {
        var harness = new GatewayHarness().PreferenceCreated();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => harness.Gateway.CreatePaymentAsync(Instruction, cancelled.Token));
    }
}
