using Innovayse.Hostpanel.Plugins.MercadoPago.Application;
using Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure.Configuration;
using Microsoft.Extensions.Configuration;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Tests.Support;

/// <summary>A gateway wired to the fake Mercado Pago with test mode settings, ready for one test.</summary>
internal sealed class GatewayHarness
{
    /// <summary>The test access token every harness is configured with; tests assert it never leaks.</summary>
    public const string TestToken = "TEST-5551234-token-TEST-VALUE";

    /// <summary>The production access token every harness is configured with; tests assert it never leaks.</summary>
    public const string LiveToken = "APP_USR-7771234-token-LIVE-VALUE";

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
        Gateway = new MercadoPagoPaymentGateway(configuration, Logger, new HttpClient(Handler));
    }

    /// <summary>Gets the fake Mercado Pago the gateway talks to.</summary>
    public FakeHttpMessageHandler Handler { get; } = new();

    /// <summary>Gets the logger the gateway writes to, which keeps every entry for assertions.</summary>
    public CapturingLogger<MercadoPagoPaymentGateway> Logger { get; } = new();

    /// <summary>Gets the gateway under test.</summary>
    public MercadoPagoPaymentGateway Gateway { get; }

    /// <summary>Builds the full configuration key of a setting, the way the SDK base class reads it.</summary>
    /// <param name="name">The setting key.</param>
    /// <returns>The key.</returns>
    private static string Key(string name)
    {
        return $"integration:{MercadoPagoPaymentGateway.PluginId}:{name}";
    }
}
