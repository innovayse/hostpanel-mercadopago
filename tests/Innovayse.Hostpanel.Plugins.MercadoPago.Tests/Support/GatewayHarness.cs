using System.Net;
using Innovayse.Hostpanel.Plugins.MercadoPago.Application;
using Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure.Configuration;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Time.Testing;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Tests.Support;

/// <summary>A gateway wired to the fake Mercado Pago with test mode settings, ready for one test.</summary>
internal sealed class GatewayHarness
{
    /// <summary>The test access token every harness is configured with; tests assert it never leaks.</summary>
    public const string TestToken = "TEST-5551234-token-TEST-VALUE";

    /// <summary>The production access token every harness is configured with; tests assert it never leaks.</summary>
    public const string LiveToken = "APP_USR-7771234-token-LIVE-VALUE";

    /// <summary>The <c>Authorization</c> header a call made with the test token carries.</summary>
    public const string TestAuthorization = "Bearer " + TestToken;

    /// <summary>The <c>Authorization</c> header a call made with the production token carries.</summary>
    public const string LiveAuthorization = "Bearer " + LiveToken;

    /// <summary>Initializes the harness.</summary>
    /// <param name="overrides">Settings to replace; a <see langword="null"/> value removes the setting.</param>
    public GatewayHarness(IReadOnlyDictionary<string, string?>? overrides = null)
    {
        var settings = new Dictionary<string, string?>
        {
            [Key(MercadoPagoConfigKeys.Mode)] = "test",
            [Key(MercadoPagoConfigKeys.TestAccessToken)] = TestToken,
            [Key(MercadoPagoConfigKeys.LiveAccessToken)] = LiveToken,
            [Key(MercadoPagoConfigKeys.Currency)] = "ARS",
        };
        foreach (var (name, value) in overrides ?? new Dictionary<string, string?>())
        {
            settings[Key(name)] = value;
        }

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        Gateway = new MercadoPagoPaymentGateway(configuration, Logger, new HttpClient(Handler), Clock);
    }

    /// <summary>Gets the fake Mercado Pago the gateway talks to.</summary>
    public FakeHttpMessageHandler Handler { get; } = new();

    /// <summary>Gets the logger the gateway writes to, which keeps every entry for assertions.</summary>
    public CapturingLogger<MercadoPagoPaymentGateway> Logger { get; } = new();

    /// <summary>
    /// Gets the clock the gateway reads, which starts at <see cref="MercadoPagoSamples.Instant"/> and moves only when a
    /// test moves it.
    /// </summary>
    public FakeTimeProvider Clock { get; } = new(MercadoPagoSamples.Instant);

    /// <summary>Gets the gateway under test.</summary>
    public MercadoPagoPaymentGateway Gateway { get; }

    /// <summary>Builds a harness with one setting replaced.</summary>
    /// <param name="key">The setting key.</param>
    /// <param name="value">The setting value; <see langword="null"/> removes the setting.</param>
    /// <returns>The harness.</returns>
    public static GatewayHarness With(string key, string? value)
    {
        return new GatewayHarness(new Dictionary<string, string?> { [key] = value });
    }

    /// <summary>Builds a harness with several settings replaced.</summary>
    /// <param name="settings">The setting keys and values; a <see langword="null"/> value removes the setting.</param>
    /// <returns>The harness.</returns>
    public static GatewayHarness With(params (string Key, string? Value)[] settings)
    {
        return new GatewayHarness(settings.ToDictionary(s => s.Key, s => s.Value));
    }

    /// <summary>Makes the payment search answer with the given payments.</summary>
    /// <param name="payments">The payments, as JSON objects; none for an order nobody has paid.</param>
    /// <returns>The harness.</returns>
    public GatewayHarness Payments(params string[] payments)
    {
        Handler.Reply(
            HttpMethod.Get,
            MercadoPagoSamples.SearchPath,
            HttpStatusCode.OK,
            MercadoPagoSamples.Search(payments));
        return this;
    }

    /// <summary>Makes the read of the sample payment by its id answer with the given payment.</summary>
    /// <param name="payment">The payment, as a JSON object.</param>
    /// <returns>The harness.</returns>
    public GatewayHarness PaymentRead(string payment)
    {
        Handler.Reply(HttpMethod.Get, MercadoPagoSamples.PaymentPath, HttpStatusCode.OK, payment);
        return this;
    }

    /// <summary>Makes the preference search answer with the given preferences.</summary>
    /// <param name="preferences">The preferences, as JSON objects.</param>
    /// <returns>The harness.</returns>
    public GatewayHarness Preferences(params string[] preferences)
    {
        Handler.Reply(
            HttpMethod.Get,
            MercadoPagoSamples.PreferenceSearchPath,
            HttpStatusCode.OK,
            MercadoPagoSamples.PreferenceSearch(preferences));
        return this;
    }

    /// <summary>Makes the preferences endpoint answer with a created preference.</summary>
    /// <returns>The harness.</returns>
    public GatewayHarness PreferenceCreated()
    {
        Handler.Reply(
            HttpMethod.Post,
            MercadoPagoSamples.PreferencesPath,
            HttpStatusCode.Created,
            MercadoPagoSamples.Preference());
        return this;
    }

    /// <summary>Makes the refund endpoint accept a refund with the given status.</summary>
    /// <param name="status">The status word of the refund Mercado Pago answers with.</param>
    /// <returns>The harness.</returns>
    public GatewayHarness RefundCreated(string status = "approved")
    {
        Handler.Reply(
            HttpMethod.Post,
            MercadoPagoSamples.RefundsPath,
            HttpStatusCode.Created,
            MercadoPagoSamples.Refund(status));
        return this;
    }

    /// <summary>Makes the list of refunds of the sample payment answer with the given refunds.</summary>
    /// <param name="refunds">The refunds, as JSON objects.</param>
    /// <returns>The harness.</returns>
    public GatewayHarness RefundsListed(params string[] refunds)
    {
        Handler.Reply(
            HttpMethod.Get,
            MercadoPagoSamples.RefundsPath,
            HttpStatusCode.OK,
            MercadoPagoSamples.RefundList(refunds));
        return this;
    }

    /// <summary>Makes the account read answer with an account that carries the given tags.</summary>
    /// <param name="tags">The tags of the account.</param>
    /// <returns>The harness.</returns>
    public GatewayHarness Account(params string[] tags)
    {
        Handler.Reply(
            HttpMethod.Get,
            MercadoPagoSamples.AccountPath,
            HttpStatusCode.OK,
            MercadoPagoSamples.Account(tags));
        return this;
    }

    /// <summary>Asserts that at least one call was made and that every call carried one authorisation.</summary>
    /// <param name="authorization">The expected <c>Authorization</c> header value.</param>
    public void AssertEveryCallUsed(string authorization)
    {
        Assert.NotEmpty(Handler.Requests);
        Assert.All(Handler.Requests, request => Assert.Equal(authorization, request.Headers["Authorization"]));
    }

    /// <summary>Builds the full configuration key of a setting, the way the SDK base class reads it.</summary>
    /// <param name="name">The setting key.</param>
    /// <returns>The key.</returns>
    private static string Key(string name)
    {
        return $"integration:{MercadoPagoPaymentGateway.PluginId}:{name}";
    }
}
