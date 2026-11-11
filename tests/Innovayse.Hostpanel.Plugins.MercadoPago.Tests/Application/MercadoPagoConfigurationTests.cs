using System.Net;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.MercadoPago.Application;
using Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.MercadoPago.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Tests.Application;

/// <summary>
/// The settings: the currency, the mode, and the separation of test and production credentials before any call.
/// </summary>
public sealed class MercadoPagoConfigurationTests
{
    /// <summary>Builds the overrides of a harness.</summary>
    /// <param name="key">The setting key.</param>
    /// <param name="value">The setting value; <see langword="null"/> removes the setting.</param>
    /// <returns>The overrides.</returns>
    private static Dictionary<string, string?> Setting(string key, string? value)
    {
        return new Dictionary<string, string?> { [key] = value };
    }

    /// <summary>Builds a harness whose search answers with no payments, so a call that gets through succeeds.</summary>
    /// <param name="overrides">Settings to replace.</param>
    /// <returns>The harness.</returns>
    private static GatewayHarness HarnessWithEmptySearch(IReadOnlyDictionary<string, string?> overrides)
    {
        var harness = new GatewayHarness(overrides);
        harness.Handler.Reply(
            HttpMethod.Get, MercadoPagoSamples.SearchPath, HttpStatusCode.OK, MercadoPagoSamples.Search());
        return harness;
    }

    /// <summary>The currency the host compares is the numeric code of the configured currency.</summary>
    /// <param name="alpha">The configured code.</param>
    /// <param name="numeric">The expected numeric code.</param>
    [Theory]
    [InlineData("ARS", "032")]
    [InlineData("brl", "986")]
    [InlineData(" CLP ", "152")]
    [InlineData("MXN", "484")]
    public void CurrencyCode_IsTheNumericCodeOfTheConfiguredCurrency(string alpha, string numeric)
    {
        var harness = new GatewayHarness(Setting(MercadoPagoConfigKeys.Currency, alpha));

        Assert.Equal(numeric, harness.Gateway.CurrencyCode);
    }

    /// <summary>A missing currency means Argentine pesos.</summary>
    /// <param name="value">The setting value.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void CurrencyCode_DefaultsToArgentinePesos(string? value)
    {
        var harness = new GatewayHarness(Setting(MercadoPagoConfigKeys.Currency, value));

        Assert.Equal("032", harness.Gateway.CurrencyCode);
    }

    /// <summary>A currency the plugin does not charge in is refused.</summary>
    [Fact]
    public void CurrencyCode_RefusesAnUnsupportedCurrency()
    {
        var harness = new GatewayHarness(Setting(MercadoPagoConfigKeys.Currency, "USD"));

        Assert.Throws<InvalidOperationException>(() => harness.Gateway.CurrencyCode);
    }

    /// <summary>The plugin charges in exactly the configured currency, so the host offers it for no other.</summary>
    [Fact]
    public void AcceptsCurrency_IsTrueOnlyForTheConfiguredCurrency()
    {
        IPaymentPlugin gateway = new GatewayHarness(Setting(MercadoPagoConfigKeys.Currency, "BRL")).Gateway;

        Assert.True(gateway.AcceptsCurrency("986"));
        Assert.False(gateway.AcceptsCurrency("032"));
        Assert.False(gateway.AcceptsCurrency("840"));
    }

    /// <summary>The plugin id is the one the settings are stored under.</summary>
    [Fact]
    public void PluginId_IsMercadoPago()
    {
        Assert.Equal("mercadopago", MercadoPagoPaymentGateway.PluginId);
    }

    /// <summary>
    /// A mode that is neither test nor live is refused, so a typo cannot reach real money, and nothing is sent.
    /// </summary>
    /// <param name="mode">The mode setting.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("sandbox")]
    [InlineData("production")]
    [InlineData("1")]
    public async Task GetStatusAsync_RefusesAModeThatIsNotUnderstood(string mode)
    {
        var harness = HarnessWithEmptySearch(Setting(MercadoPagoConfigKeys.Mode, mode));

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => harness.Gateway.GetStatusAsync(MercadoPagoSamples.OrderReference, CancellationToken.None));

        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>A missing mode means test, so a half-configured plugin moves no real money.</summary>
    /// <param name="mode">The mode setting.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    public async Task GetStatusAsync_DefaultsToTheTestMode(string? mode)
    {
        var harness = HarnessWithEmptySearch(Setting(MercadoPagoConfigKeys.Mode, mode));

        await harness.Gateway.GetStatusAsync(MercadoPagoSamples.OrderReference, CancellationToken.None);

        Assert.Equal("Bearer " + GatewayHarness.TestToken, harness.Handler.Requests.Single().Headers["Authorization"]);
    }

    /// <summary>The mode is read without regard to case or spaces.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_ReadsTheModeWithoutRegardToCaseOrSpaces()
    {
        var harness = HarnessWithEmptySearch(Setting(MercadoPagoConfigKeys.Mode, " LIVE "));

        await harness.Gateway.GetStatusAsync(MercadoPagoSamples.OrderReference, CancellationToken.None);

        Assert.Equal("Bearer " + GatewayHarness.LiveToken, harness.Handler.Requests.Single().Headers["Authorization"]);
    }

    /// <summary>A token with spaces around it, as it is often pasted, is trimmed.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_TrimsThePastedToken()
    {
        var harness = HarnessWithEmptySearch(
            Setting(MercadoPagoConfigKeys.TestAccessToken, "  " + GatewayHarness.TestToken + " "));

        await harness.Gateway.GetStatusAsync(MercadoPagoSamples.OrderReference, CancellationToken.None);

        Assert.Equal("Bearer " + GatewayHarness.TestToken, harness.Handler.Requests.Single().Headers["Authorization"]);
    }

    /// <summary>The test mode accepts the access token of a test user, which looks like a production token.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_InTestMode_AcceptsATestUserToken()
    {
        const string testUserToken = "APP_USR-4441234-testuser-VALUE";
        var harness = HarnessWithEmptySearch(Setting(MercadoPagoConfigKeys.TestAccessToken, testUserToken));

        await harness.Gateway.GetStatusAsync(MercadoPagoSamples.OrderReference, CancellationToken.None);

        Assert.Equal("Bearer " + testUserToken, harness.Handler.Requests.Single().Headers["Authorization"]);
    }

    /// <summary>
    /// The token of the mode is required: without it nothing is sent, and the message names the setting and not a
    /// token.
    /// </summary>
    /// <param name="mode">The mode.</param>
    /// <param name="setting">The setting that is missing.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("test", MercadoPagoConfigKeys.TestAccessToken)]
    [InlineData("live", MercadoPagoConfigKeys.LiveAccessToken)]
    public async Task GetStatusAsync_RefusesWhenTheTokenOfTheModeIsMissing(string mode, string setting)
    {
        var overrides = new Dictionary<string, string?>
        {
            [MercadoPagoConfigKeys.Mode] = mode,
            [setting] = " ",
        };
        var harness = HarnessWithEmptySearch(overrides);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => harness.Gateway.GetStatusAsync(MercadoPagoSamples.OrderReference, CancellationToken.None));

        Assert.Contains(setting, ex.Message, StringComparison.Ordinal);
        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>
    /// Test credentials in live mode are refused before any call, and the message never carries the token.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_InLiveMode_RefusesTestCredentials()
    {
        const string testCredentials = "TEST-8881234-credentials-SECRET";
        var overrides = new Dictionary<string, string?>
        {
            [MercadoPagoConfigKeys.Mode] = "live",
            [MercadoPagoConfigKeys.LiveAccessToken] = testCredentials,
        };
        var harness = HarnessWithEmptySearch(overrides);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => harness.Gateway.GetStatusAsync(MercadoPagoSamples.OrderReference, CancellationToken.None));

        Assert.Contains(MercadoPagoConfigKeys.LiveAccessToken, ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(testCredentials, ex.Message, StringComparison.Ordinal);
        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>
    /// A token that is not in the form of an access token is refused before any call, and never repeated.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("not-a-token")]
    [InlineData("TEST-has a space")]
    public async Task GetStatusAsync_RefusesATokenOfNoKnownForm(string token)
    {
        var harness = HarnessWithEmptySearch(Setting(MercadoPagoConfigKeys.TestAccessToken, token));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => harness.Gateway.GetStatusAsync(MercadoPagoSamples.OrderReference, CancellationToken.None));

        Assert.DoesNotContain(token, ex.Message, StringComparison.Ordinal);
        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>
    /// One token saved in both settings cannot tell test from live, so both modes refuse it before any call.
    /// </summary>
    /// <param name="mode">The mode.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("test")]
    [InlineData("live")]
    public async Task GetStatusAsync_RefusesTheSameTokenInBothSettings(string mode)
    {
        const string shared = "APP_USR-6661234-shared-SECRET";
        var overrides = new Dictionary<string, string?>
        {
            [MercadoPagoConfigKeys.Mode] = mode,
            [MercadoPagoConfigKeys.TestAccessToken] = shared,
            [MercadoPagoConfigKeys.LiveAccessToken] = shared,
        };
        var harness = HarnessWithEmptySearch(overrides);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => harness.Gateway.GetStatusAsync(MercadoPagoSamples.OrderReference, CancellationToken.None));

        Assert.DoesNotContain(shared, ex.Message, StringComparison.Ordinal);
        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>A refund and a new payment meet the same checks as a status read, before any call.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task EveryOperation_RefusesTheSameBadCredentialsBeforeAnyCall()
    {
        var harness = HarnessWithEmptySearch(Setting(MercadoPagoConfigKeys.TestAccessToken, "not-a-token"));
        var instruction = new PaymentInstruction(
            MercadoPagoSamples.OrderReference, 1050, "https://panel.example/i/1", null, null);
        var refund = new RefundInstruction(MercadoPagoSamples.OrderReference, 400, "refund-1", 0);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => harness.Gateway.CreatePaymentAsync(instruction, CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => harness.Gateway.RefundAsync(refund, CancellationToken.None));

        Assert.Empty(harness.Handler.Requests);
    }
}
