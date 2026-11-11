using System.Net;
using System.Text.Json;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.MercadoPago.Domain.Enums;
using Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure.Exceptions;
using Innovayse.Hostpanel.Plugins.MercadoPago.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Tests.Application;

/// <summary>Starting a payment: the preference that is sent, and the checkout address that comes back.</summary>
public sealed class MercadoPagoCreatePaymentTests
{
    /// <summary>The address the payer returns to.</summary>
    private const string ReturnUrl = "https://panel.example/invoices/1001";

    /// <summary>A payment of 10.50 pesos for the sample order.</summary>
    private static readonly PaymentInstruction Instruction =
        new(MercadoPagoSamples.OrderReference, 1050, ReturnUrl, "Hosting, one month", "en");

    /// <summary>Builds a harness whose preferences endpoint answers with a created preference.</summary>
    /// <param name="overrides">Settings to replace.</param>
    /// <returns>The harness.</returns>
    private static GatewayHarness HarnessWithPreference(IReadOnlyDictionary<string, string?>? overrides = null)
    {
        var harness = new GatewayHarness(overrides);
        harness.Handler.Reply(
            HttpMethod.Post,
            MercadoPagoSamples.PreferencesPath,
            HttpStatusCode.Created,
            MercadoPagoSamples.Preference());
        return harness;
    }

    /// <summary>
    /// A payment creates one preference and hands the host the order number and the Mercado Pago checkout address.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_CreatesAPreferenceAndReturnsTheCheckoutAddress()
    {
        var harness = HarnessWithPreference();

        var session = await harness.Gateway.CreatePaymentAsync(Instruction, CancellationToken.None);

        Assert.Equal(MercadoPagoSamples.OrderReference, session.GatewayOrderId);
        Assert.Equal(MercadoPagoSamples.CheckoutUrl, session.RedirectUrl);
        var sent = Assert.Single(harness.Handler.Requests);
        Assert.Equal(HttpMethod.Post, sent.Method);
        Assert.Equal("api.mercadopago.com", sent.Host);
        Assert.Equal("Bearer " + GatewayHarness.TestToken, sent.Headers["Authorization"]);
        Assert.False(sent.Headers.ContainsKey("X-Idempotency-Key"));
    }

    /// <summary>
    /// The preference carries one item for the exact amount as a decimal, the order number as the reference and the
    /// return address.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_SendsTheItemTheReferenceAndTheReturnAddress()
    {
        var harness = HarnessWithPreference();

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

    /// <summary>Without a description the item is titled with the order number.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_TitlesTheItemWithTheOrderNumber_WhenThereIsNoDescription()
    {
        var harness = HarnessWithPreference();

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
        var harness = HarnessWithPreference();

        await harness.Gateway.CreatePaymentAsync(
            Instruction with { Description = new string('x', 600) }, CancellationToken.None);

        using var body = JsonDocument.Parse(harness.Handler.Requests.Single().Body);
        Assert.Equal(250, body.RootElement.GetProperty("items")[0].GetProperty("title").GetString()?.Length);
    }

    /// <summary>A currency with no decimals is charged as a whole number.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_ChargesWholeAmounts_InACurrencyWithoutDecimals()
    {
        var harness = HarnessWithPreference(
            new Dictionary<string, string?> { [MercadoPagoConfigKeys.Currency] = "CLP" });

        await harness.Gateway.CreatePaymentAsync(Instruction with { AmountMinor = 1050 }, CancellationToken.None);

        using var body = JsonDocument.Parse(harness.Handler.Requests.Single().Body);
        var item = body.RootElement.GetProperty("items")[0];
        Assert.Equal("CLP", item.GetProperty("currency_id").GetString());
        Assert.Equal(1050m, item.GetProperty("unit_price").GetDecimal());
    }

    /// <summary>In live mode the production token authorises the call.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_InLiveMode_UsesTheProductionToken()
    {
        var harness = HarnessWithPreference(new Dictionary<string, string?> { [MercadoPagoConfigKeys.Mode] = "live" });

        await harness.Gateway.CreatePaymentAsync(Instruction, CancellationToken.None);

        Assert.Equal("Bearer " + GatewayHarness.LiveToken, harness.Handler.Requests.Single().Headers["Authorization"]);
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

    /// <summary>
    /// A blank order number or an amount that is not positive is refused before Mercado Pago is called.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_RefusesABlankOrderNumberAndANonPositiveAmount()
    {
        var harness = new GatewayHarness();

        await Assert.ThrowsAsync<ArgumentException>(
            () => harness.Gateway.CreatePaymentAsync(Instruction with { OrderNumber = " " }, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => harness.Gateway.CreatePaymentAsync(Instruction with { AmountMinor = 0 }, CancellationToken.None));

        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>
    /// A refusal by Mercado Pago is raised with its status and code, and neither the token nor the vendor's message
    /// appears anywhere.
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
            MercadoPagoSamples.Error("unauthorized"));

        var ex = await Assert.ThrowsAsync<MercadoPagoApiException>(
            () => harness.Gateway.CreatePaymentAsync(Instruction, CancellationToken.None));

        Assert.Equal(MercadoPagoFailureKind.Refused, ex.Kind);
        Assert.Equal(HttpStatusCode.Unauthorized, ex.HttpStatus);
        Assert.Equal("unauthorized", ex.ErrorCode);
        Assert.DoesNotContain(GatewayHarness.TestToken, ex.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("secret detail", ex.ToString(), StringComparison.Ordinal);
        Assert.All(
            harness.Logger.Entries,
            entry => Assert.DoesNotContain(GatewayHarness.TestToken, entry.Message, StringComparison.Ordinal));
    }

    /// <summary>
    /// A call whose token is already cancelled stays a cancellation and is not turned into a Mercado Pago failure.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_KeepsACancellationACancellation()
    {
        var harness = HarnessWithPreference();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => harness.Gateway.CreatePaymentAsync(Instruction, cancelled.Token));
    }
}
