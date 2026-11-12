using System.Net;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.MercadoPago.Application;
using Innovayse.Hostpanel.Plugins.MercadoPago.Domain.Enums;
using Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure.Exceptions;
using Innovayse.Hostpanel.Plugins.MercadoPago.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Tests.Application;

/// <summary>
/// The settings: the currency, the mode, and the separation of test and production credentials before any call.
/// </summary>
public sealed class MercadoPagoConfigurationTests
{
    /// <summary>The access token of a test seller account, which looks like a production token.</summary>
    private const string TestSellerToken = "APP_USR-4441234-testuser-VALUE";

    /// <summary>The tag Mercado Pago puts on a test user.</summary>
    private const string TestUserTag = "test_user";

    /// <summary>A payment of 10.50 pesos for the sample order.</summary>
    private static readonly PaymentInstruction Instruction =
        new(MercadoPagoSamples.OrderReference, 1050, "https://panel.example/i/1", null, null);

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
        var harness = GatewayHarness.With(MercadoPagoConfigKeys.Currency, alpha);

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
        var harness = GatewayHarness.With(MercadoPagoConfigKeys.Currency, value);

        Assert.Equal("032", harness.Gateway.CurrencyCode);
    }

    /// <summary>A currency the plugin does not charge in is refused.</summary>
    [Fact]
    public void CurrencyCode_RefusesAnUnsupportedCurrency()
    {
        var harness = GatewayHarness.With(MercadoPagoConfigKeys.Currency, "USD");

        Assert.Throws<InvalidOperationException>(() => harness.Gateway.CurrencyCode);
    }

    /// <summary>The plugin charges in exactly the configured currency, so the host offers it for no other.</summary>
    /// <param name="invoiceCurrency">The numeric code of the invoice currency.</param>
    /// <param name="expected">Whether the plugin accepts it.</param>
    [Theory]
    [InlineData("986", true)]
    [InlineData("032", false)]
    [InlineData("840", false)]
    public void AcceptsCurrency_IsTrueOnlyForTheConfiguredCurrency(string invoiceCurrency, bool expected)
    {
        IPaymentPlugin gateway = GatewayHarness.With(MercadoPagoConfigKeys.Currency, "BRL").Gateway;

        Assert.Equal(expected, gateway.AcceptsCurrency(invoiceCurrency));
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
        var harness = GatewayHarness.With(MercadoPagoConfigKeys.Mode, mode).Payments();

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
        var harness = GatewayHarness.With(MercadoPagoConfigKeys.Mode, mode).Payments().Preferences();

        await harness.Gateway.GetStatusAsync(MercadoPagoSamples.OrderReference, CancellationToken.None);

        harness.AssertEveryCallUsed(GatewayHarness.TestAuthorization);
    }

    /// <summary>The mode is read without regard to case or spaces.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_ReadsTheModeWithoutRegardToCaseOrSpaces()
    {
        var harness = GatewayHarness.With(MercadoPagoConfigKeys.Mode, " LIVE ").Payments().Preferences();

        await harness.Gateway.GetStatusAsync(MercadoPagoSamples.OrderReference, CancellationToken.None);

        harness.AssertEveryCallUsed(GatewayHarness.LiveAuthorization);
    }

    /// <summary>A token with spaces around it, as it is often pasted, is trimmed.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_TrimsThePastedToken()
    {
        var harness = GatewayHarness
            .With(MercadoPagoConfigKeys.TestAccessToken, "  " + GatewayHarness.TestToken + " ")
            .Payments()
            .Preferences();

        await harness.Gateway.GetStatusAsync(MercadoPagoSamples.OrderReference, CancellationToken.None);

        harness.AssertEveryCallUsed(GatewayHarness.TestAuthorization);
    }

    /// <summary>
    /// A status read takes the token that looks like a production one in the test mode as it is: it starts no payment,
    /// so it needs no proof of the account.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_InTestMode_AcceptsAProductionLookingToken_WithoutReadingTheAccount()
    {
        var harness = GatewayHarness
            .With(MercadoPagoConfigKeys.TestAccessToken, TestSellerToken)
            .Payments()
            .Preferences();

        await harness.Gateway.GetStatusAsync(MercadoPagoSamples.OrderReference, CancellationToken.None);

        harness.AssertEveryCallUsed("Bearer " + TestSellerToken);
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Get, MercadoPagoSamples.AccountPath));
    }

    /// <summary>
    /// A refund takes the token that looks like a production one in the test mode as it is, like a status read: it
    /// starts no payment, so the kind of account is checked only when a payment starts and never at a refund.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_InTestMode_AcceptsAProductionLookingToken_WithoutReadingTheAccount()
    {
        var harness = GatewayHarness
            .With(MercadoPagoConfigKeys.TestAccessToken, TestSellerToken)
            .Payments(MercadoPagoSamples.Payment())
            .RefundCreated();
        var refund = new RefundInstruction(MercadoPagoSamples.OrderReference, 400, "refund-1", AlreadyRefundedMinor: 0);

        await harness.Gateway.RefundAsync(refund, CancellationToken.None);

        harness.AssertEveryCallUsed("Bearer " + TestSellerToken);
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Get, MercadoPagoSamples.AccountPath));
    }

    /// <summary>
    /// A token that looks like a production one in the test mode starts a payment only after the account says it is a
    /// test user: the account is read first, with that token, and then the preference is made.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_InTestMode_AcceptsAProductionLookingToken_OfATestUser()
    {
        var harness = GatewayHarness
            .With(MercadoPagoConfigKeys.TestAccessToken, TestSellerToken)
            .Account(TestUserTag)
            .PreferenceCreated();

        await harness.Gateway.CreatePaymentAsync(Instruction, CancellationToken.None);

        Assert.Equal(
            new[] { MercadoPagoSamples.AccountPath, MercadoPagoSamples.PreferencesPath },
            harness.Handler.Requests.Select(r => r.Path).ToArray());
        harness.AssertEveryCallUsed("Bearer " + TestSellerToken);
    }

    /// <summary>
    /// A token that looks like a production one in the test mode, whose account is not marked as a test user, starts no
    /// payment: nothing but the account read is sent, and the message names the setting and not the token.
    /// </summary>
    /// <param name="tags">The tags the account carries, separated by a comma; empty for none.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("")]
    [InlineData("seller")]
    [InlineData("seller,verified")]
    [InlineData("Test_User")]
    public async Task CreatePaymentAsync_InTestMode_RefusesAProductionLookingToken_OfARealAccount(string tags)
    {
        var harness = GatewayHarness
            .With(MercadoPagoConfigKeys.TestAccessToken, TestSellerToken)
            .Account(tags.Split(',', StringSplitOptions.RemoveEmptyEntries))
            .PreferenceCreated();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => harness.Gateway.CreatePaymentAsync(Instruction, CancellationToken.None));

        Assert.Contains(MercadoPagoConfigKeys.TestAccessToken, ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(TestSellerToken, ex.Message, StringComparison.Ordinal);
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Post, MercadoPagoSamples.PreferencesPath));
    }

    /// <summary>An account answer without tags proves nothing and is refused the same way.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_InTestMode_RefusesAnAccountAnswerWithoutTags()
    {
        var harness = GatewayHarness.With(MercadoPagoConfigKeys.TestAccessToken, TestSellerToken).PreferenceCreated();
        harness.Handler.Reply(HttpMethod.Get, MercadoPagoSamples.AccountPath, HttpStatusCode.OK, "{\"id\":1}");

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => harness.Gateway.CreatePaymentAsync(Instruction, CancellationToken.None));

        Assert.Equal(0, harness.Handler.Count(HttpMethod.Post, MercadoPagoSamples.PreferencesPath));
    }

    /// <summary>
    /// When the account cannot be read the payment is not started: the failure is raised and no preference is made.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_InTestMode_RaisesWhenTheAccountCannotBeRead()
    {
        var harness = GatewayHarness.With(MercadoPagoConfigKeys.TestAccessToken, TestSellerToken).PreferenceCreated();
        harness.Handler.Reply(
            HttpMethod.Get,
            MercadoPagoSamples.AccountPath,
            HttpStatusCode.Unauthorized,
            MercadoPagoSamples.Error());

        var ex = await Assert.ThrowsAsync<MercadoPagoApiException>(
            () => harness.Gateway.CreatePaymentAsync(Instruction, CancellationToken.None));

        Assert.Equal(MercadoPagoFailureKind.Unauthorized, ex.Kind);
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Post, MercadoPagoSamples.PreferencesPath));
    }

    /// <summary>
    /// In live mode the account is read too, and an account marked as a test user is refused: the plugin starts no
    /// payment that would move no money, and the message names the setting and not the token.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_InLiveMode_RefusesAnAccountThatIsATestUser()
    {
        var harness = GatewayHarness
            .With(MercadoPagoConfigKeys.Mode, "live")
            .Account("seller", TestUserTag)
            .PreferenceCreated();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => harness.Gateway.CreatePaymentAsync(Instruction, CancellationToken.None));

        Assert.Contains(MercadoPagoConfigKeys.LiveAccessToken, ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(GatewayHarness.LiveToken, ex.Message, StringComparison.Ordinal);
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Post, MercadoPagoSamples.PreferencesPath));
        harness.AssertEveryCallUsed(GatewayHarness.LiveAuthorization);
    }

    /// <summary>In live mode an account that cannot be read starts no payment either.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_InLiveMode_RaisesWhenTheAccountCannotBeRead()
    {
        var harness = GatewayHarness.With(MercadoPagoConfigKeys.Mode, "live").PreferenceCreated();
        harness.Handler.Reply(
            HttpMethod.Get,
            MercadoPagoSamples.AccountPath,
            HttpStatusCode.Forbidden,
            MercadoPagoSamples.Error());

        var ex = await Assert.ThrowsAsync<MercadoPagoApiException>(
            () => harness.Gateway.CreatePaymentAsync(Instruction, CancellationToken.None));

        Assert.Equal(MercadoPagoFailureKind.Unauthorized, ex.Kind);
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Post, MercadoPagoSamples.PreferencesPath));
    }

    /// <summary>
    /// The token of the mode is required: without it nothing is sent, and the message names the setting and does not
    /// repeat any token.
    /// </summary>
    /// <param name="mode">The mode.</param>
    /// <param name="setting">The setting that is missing.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("test", MercadoPagoConfigKeys.TestAccessToken)]
    [InlineData("live", MercadoPagoConfigKeys.LiveAccessToken)]
    public async Task GetStatusAsync_RefusesWhenTheTokenOfTheModeIsMissing(string mode, string setting)
    {
        var harness = GatewayHarness.With((MercadoPagoConfigKeys.Mode, mode), (setting, " ")).Payments();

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
        var harness = GatewayHarness
            .With((MercadoPagoConfigKeys.Mode, "live"), (MercadoPagoConfigKeys.LiveAccessToken, testCredentials))
            .Payments();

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
        var harness = GatewayHarness.With(MercadoPagoConfigKeys.TestAccessToken, token).Payments();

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
        var harness = GatewayHarness
            .With(
                (MercadoPagoConfigKeys.Mode, mode),
                (MercadoPagoConfigKeys.TestAccessToken, shared),
                (MercadoPagoConfigKeys.LiveAccessToken, shared))
            .Payments();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => harness.Gateway.GetStatusAsync(MercadoPagoSamples.OrderReference, CancellationToken.None));

        Assert.DoesNotContain(shared, ex.Message, StringComparison.Ordinal);
        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>A new payment meets the same checks as a status read, before any call.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_RefusesBadCredentialsBeforeAnyCall()
    {
        var harness = GatewayHarness.With(MercadoPagoConfigKeys.TestAccessToken, "not-a-token").Payments();

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => harness.Gateway.CreatePaymentAsync(Instruction, CancellationToken.None));

        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>A refund meets the same checks as a status read, before any call.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_RefusesBadCredentialsBeforeAnyCall()
    {
        var harness = GatewayHarness.With(MercadoPagoConfigKeys.TestAccessToken, "not-a-token").Payments();
        var refund = new RefundInstruction(MercadoPagoSamples.OrderReference, 400, "refund-1", 0);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => harness.Gateway.RefundAsync(refund, CancellationToken.None));

        Assert.Empty(harness.Handler.Requests);
    }
}
