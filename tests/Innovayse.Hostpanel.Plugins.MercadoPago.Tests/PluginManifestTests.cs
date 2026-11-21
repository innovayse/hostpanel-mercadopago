using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Xml.Linq;
using Hostpanel.Sdk.Plugins.Endpoints;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Manifest;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.MercadoPago.Application;
using Innovayse.Hostpanel.Plugins.MercadoPago.Domain;
using Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.MercadoPago.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Tests;

/// <summary>The shipped <c>plugin.json</c>: it must read as the SDK's manifest and agree with the code.</summary>
public sealed class PluginManifestTests
{
    /// <summary>
    /// The SHA-256 of the official logo shapes, each as <c>class|path data</c>, joined by a line feed, in file order.
    /// </summary>
    private const string OfficialLogoShapesDigest = "edd4fc5954e54c5de8fff2e0cb88e631b94abb26c90650bd340087f45da5589e";

    /// <summary>
    /// Reads the manifest the way the SDK types describe it: camelCase names, enum names in any case.
    /// </summary>
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    /// <summary>Loads the manifest as written in the repository.</summary>
    /// <returns>The manifest.</returns>
    private static PluginManifest Load()
    {
        return JsonSerializer.Deserialize<PluginManifest>(PluginFiles.ReadManifestText(), Options)!;
    }

    /// <summary>
    /// The manifest declares version 2, a payment plugin, and the id the code reads its settings under.
    /// </summary>
    [Fact]
    public void Manifest_DeclaresAV2PaymentPlugin()
    {
        var manifest = Load();

        Assert.Equal(2, manifest.ManifestVersion);
        Assert.Equal(PluginType.Payment, manifest.Type);
        Assert.Equal(MercadoPagoPaymentGateway.PluginId, manifest.Id);
        Assert.Matches("^[a-z0-9-]{1,64}$", manifest.Id);
        Assert.Equal("1.0", manifest.SdkVersion);
        Assert.True(manifest.ShowInIntegrations);
    }

    /// <summary>
    /// The manifest declares the endpoints capability and the one callback route, the payment webhook, and the gateway
    /// implements the contract behind them. The route has no permission and does not stream, and the plugin declares no
    /// page and no external origin.
    /// </summary>
    [Fact]
    public void Manifest_DeclaresTheEndpointsCapabilityAndTheWebhookRoute()
    {
        var manifest = Load();

        Assert.Equal(new[] { PluginCapabilities.Endpoints }, manifest.Capabilities.ToArray());
        Assert.True(typeof(IPluginEndpoints).IsAssignableFrom(typeof(MercadoPagoPaymentGateway)));
        var route = Assert.Single(manifest.Api.Callbacks);
        Assert.Equal(PluginRouteMethod.Post, route.Method);
        Assert.Equal(MercadoPagoWebhook.Route, route.Path);
        Assert.Empty(manifest.Api.CallbackProblems());
        Assert.Empty(manifest.Api.Client);
        Assert.Empty(manifest.Api.Admin);
        Assert.Empty(manifest.ExternalOrigins);
    }

    /// <summary>The plugin compiles against the SDK major the host requires.</summary>
    [Fact]
    public void Plugin_IsBuiltAgainstSdkThree()
    {
        var sdk = typeof(MercadoPagoPaymentGateway).Assembly
            .GetReferencedAssemblies()
            .Single(name => name.Name == "Hostpanel.Sdk");

        Assert.Equal(3, sdk.Version!.Major);
    }

    /// <summary>The entry point names the gateway class, and that class implements the payment contract.</summary>
    [Fact]
    public void Manifest_EntryPointIsThePaymentGateway()
    {
        var manifest = Load();

        var type = typeof(MercadoPagoPaymentGateway).Assembly.GetType(manifest.EntryPoint);

        Assert.Equal(typeof(MercadoPagoPaymentGateway), type);
        Assert.True(typeof(IPaymentPlugin).IsAssignableFrom(type));
    }

    /// <summary>The manifest version equals the assembly version, so a release cannot ship a stale manifest.</summary>
    [Fact]
    public void Manifest_VersionMatchesTheAssembly()
    {
        var assembly = typeof(MercadoPagoPaymentGateway).Assembly.GetName().Version!;

        Assert.Equal(Version.Parse(Load().Version), new Version(assembly.Major, assembly.Minor, assembly.Build));
    }

    /// <summary>
    /// The settings are typed: both tokens are secrets, the mode is a select of test and live, and the currency is a
    /// select that must be filled in.
    /// </summary>
    [Fact]
    public void Manifest_DeclaresTypedSettings()
    {
        var settings = Load().GetSettings().ToDictionary(s => s.Key);

        Assert.Equal(PluginSettingType.Secret, settings[MercadoPagoConfigKeys.TestAccessToken].Type);
        Assert.Equal(PluginSettingType.Secret, settings[MercadoPagoConfigKeys.LiveAccessToken].Type);

        var mode = settings[MercadoPagoConfigKeys.Mode];
        Assert.Equal(PluginSettingType.Select, mode.Type);
        Assert.Equal(new[] { "test", "live" }, mode.Options.Select(o => o.Value).ToArray());
        Assert.Equal("test", mode.Default);
        Assert.True(mode.Required);

        var currency = settings[MercadoPagoConfigKeys.Currency];
        Assert.Equal(PluginSettingType.Select, currency.Type);
        Assert.True(currency.Required);
    }

    /// <summary>
    /// The checkout settings are optional and typed as the code reads them: whole numbers with the limits the code
    /// enforces, id lists and the descriptor as text, and the binary mode as a switch.
    /// </summary>
    [Fact]
    public void Manifest_DeclaresTheCheckoutSettingsAsOptionalAndTyped()
    {
        var settings = Load().GetSettings().ToDictionary(s => s.Key);
        var numbers = new (string Key, decimal Min, decimal Max)[]
        {
            (
                MercadoPagoConfigKeys.CheckoutLifetimeHours,
                MercadoPagoCheckoutSettings.MinLifetimeHours,
                MercadoPagoCheckoutSettings.MaxLifetimeHours),
            (MercadoPagoConfigKeys.ExpiryGraceMinutes, 0, MercadoPagoCheckoutSettings.MaxExpiryGraceMinutes),
            (
                MercadoPagoConfigKeys.MaxInstallments,
                MercadoPagoCheckoutSettings.MinInstallments,
                MercadoPagoCheckoutSettings.MaxInstallmentsLimit),
            (
                MercadoPagoConfigKeys.DefaultInstallments,
                MercadoPagoCheckoutSettings.MinInstallments,
                MercadoPagoCheckoutSettings.MaxInstallmentsLimit),
        };

        foreach (var (key, min, max) in numbers)
        {
            Assert.Equal(PluginSettingType.Number, settings[key].Type);
            Assert.False(settings[key].Required);
            Assert.Equal(min, settings[key].Min);
            Assert.Equal(max, settings[key].Max);
        }

        Assert.Equal(
            MercadoPagoCheckoutSettings.DefaultLifetimeHours.ToString(CultureInfo.InvariantCulture),
            settings[MercadoPagoConfigKeys.CheckoutLifetimeHours].Default);
        Assert.Equal(
            MercadoPagoCheckoutSettings.DefaultExpiryGraceMinutes.ToString(CultureInfo.InvariantCulture),
            settings[MercadoPagoConfigKeys.ExpiryGraceMinutes].Default);
        string[] texts =
        [
            MercadoPagoConfigKeys.ExcludedPaymentTypes,
            MercadoPagoConfigKeys.ExcludedPaymentMethods,
            MercadoPagoConfigKeys.StatementDescriptor,
        ];
        Assert.All(texts, key => Assert.Equal(PluginSettingType.Text, settings[key].Type));
        Assert.All(texts, key => Assert.False(settings[key].Required));
        Assert.Equal(PluginSettingType.Boolean, settings[MercadoPagoConfigKeys.BinaryMode].Type);
        Assert.False(settings[MercadoPagoConfigKeys.BinaryMode].Required);
        Assert.Equal(PluginSettingType.Boolean, settings[MercadoPagoConfigKeys.ExpireAtDueDate].Type);
        Assert.False(settings[MercadoPagoConfigKeys.ExpireAtDueDate].Required);
        Assert.Equal(PluginSettingType.Secret, settings[MercadoPagoConfigKeys.WebhookSecret].Type);
        Assert.False(settings[MercadoPagoConfigKeys.WebhookSecret].Required);
    }

    /// <summary>The gateway can cancel a payment, so the host may end an unpaid order's checkout pages.</summary>
    [Fact]
    public void Plugin_ImplementsTheCancelContract()
    {
        Assert.True(typeof(IPaymentCancelPlugin).IsAssignableFrom(typeof(MercadoPagoPaymentGateway)));
    }

    /// <summary>Every setting key the code reads is declared, and nothing is declared that the code ignores.</summary>
    [Fact]
    public void Manifest_DeclaresExactlyTheKeysTheCodeReads()
    {
        var declared = Load().GetSettings().Select(s => s.Key).OrderBy(k => k, StringComparer.Ordinal).ToArray();
        var read = new[]
        {
            MercadoPagoConfigKeys.Mode,
            MercadoPagoConfigKeys.TestAccessToken,
            MercadoPagoConfigKeys.LiveAccessToken,
            MercadoPagoConfigKeys.Currency,
            MercadoPagoConfigKeys.CheckoutLifetimeHours,
            MercadoPagoConfigKeys.ExpiryGraceMinutes,
            MercadoPagoConfigKeys.ExcludedPaymentTypes,
            MercadoPagoConfigKeys.ExcludedPaymentMethods,
            MercadoPagoConfigKeys.MaxInstallments,
            MercadoPagoConfigKeys.DefaultInstallments,
            MercadoPagoConfigKeys.StatementDescriptor,
            MercadoPagoConfigKeys.BinaryMode,
            MercadoPagoConfigKeys.ExpireAtDueDate,
            MercadoPagoConfigKeys.WebhookSecret,
        }.OrderBy(k => k, StringComparer.Ordinal).ToArray();

        Assert.Equal(read, declared);
    }

    /// <summary>
    /// The currency select offers exactly the currencies the code charges in: each one is known to the code, and the
    /// code knows no three letter currency the select leaves out.
    /// </summary>
    [Fact]
    public void Manifest_CurrencySelect_OffersExactlyTheCurrenciesTheCodeChargesIn()
    {
        var offered = Load().GetSettings()
            .Single(s => s.Key == MercadoPagoConfigKeys.Currency)
            .Options.Select(o => o.Value)
            .OrderBy(v => v, StringComparer.Ordinal)
            .ToList();
        var known = new List<string>();
        for (var first = 'A'; first <= 'Z'; first++)
        {
            for (var second = 'A'; second <= 'Z'; second++)
            {
                for (var third = 'A'; third <= 'Z'; third++)
                {
                    var alpha = new string([first, second, third]);
                    if (MercadoPagoCurrencies.FromSetting(alpha) is not null)
                    {
                        known.Add(alpha);
                    }
                }
            }
        }

        Assert.NotEmpty(offered);
        Assert.Equal(known, offered);
    }

    /// <summary>The select defaults are real options.</summary>
    [Fact]
    public void Manifest_SelectDefaultsAreOptions()
    {
        foreach (var setting in Load().GetSettings().Where(s => s.Type == PluginSettingType.Select))
        {
            Assert.Contains(setting.Default, setting.Options.Select(o => o.Value));
        }
    }

    /// <summary>English, Russian and Armenian define the same keys, none of them empty.</summary>
    [Fact]
    public void Manifest_DefinesTheSameTextKeysInEveryLanguage()
    {
        var locales = Load().Locales;

        Assert.Equal(new[] { "en", "hy", "ru" }, locales.Keys.OrderBy(k => k, StringComparer.Ordinal).ToArray());
        foreach (var (name, texts) in locales)
        {
            Assert.Equal(
                locales["en"].Keys.OrderBy(k => k, StringComparer.Ordinal).ToArray(),
                texts.Keys.OrderBy(k => k, StringComparer.Ordinal).ToArray());
            Assert.All(
                texts.Values,
                text => Assert.False(string.IsNullOrWhiteSpace(text), $"A text of locale {name} is empty."));
        }
    }

    /// <summary>Every label and description of a setting is a text key that exists in the English locale.</summary>
    [Fact]
    public void Manifest_SettingTextsAreKeysOfTheEnglishLocale()
    {
        var manifest = Load();

        foreach (var setting in manifest.GetSettings())
        {
            Assert.Contains(setting.Label, manifest.Locales["en"].Keys);
            Assert.NotNull(setting.Description);
            Assert.Contains(setting.Description, manifest.Locales["en"].Keys);
        }
    }

    /// <summary>
    /// The icon is Mercado Pago's official logo: the class and the path data of every shape hash to the value taken
    /// from the logo file Mercado Pago publishes (the digital use, RGB, vertical colour logo at the source named in the
    /// readme), so an edit or a redraw fails here.
    /// </summary>
    [Fact]
    public void Manifest_IconUsesTheOfficialLogoShapes()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "assets", "icon.svg");
        var shapes = XDocument.Load(path).Descendants()
            .Where(e => e.Name.LocalName == "path")
            .Select(e => (string?)e.Attribute("class") + "|" + (string?)e.Attribute("d"))
            .ToList();

        var bytes = Encoding.UTF8.GetBytes(string.Join("\n", shapes));
        var digest = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

        Assert.Equal(16, shapes.Count);
        Assert.Equal(OfficialLogoShapesDigest, digest);
    }

    /// <summary>
    /// The manifest names an icon inside the package, a hex colour for the fallback block, and the icon file ships and
    /// is a plain SVG: an <c>svg</c> root, no script, no event handler and no reference outside the document.
    /// </summary>
    [Fact]
    public void Manifest_IconIsAPlainSvgInsideThePackage()
    {
        using var manifest = PluginFiles.ReadManifest();
        var icon = manifest.RootElement.GetProperty("icon").GetString();

        Assert.Equal("assets/icon.svg", icon);
        Assert.Matches("^#[0-9a-fA-F]{6}$", manifest.RootElement.GetProperty("color").GetString());

        var path = Path.Combine(AppContext.BaseDirectory, icon!);
        Assert.True(File.Exists(path), "The icon named by plugin.json must ship beside the manifest.");

        // XDocument.Load refuses a DTD by default, so an entity cannot pull in anything external.
        var root = XDocument.Load(path).Root!;
        Assert.Equal("svg", root.Name.LocalName);
        Assert.Equal("http://www.w3.org/2000/svg", root.Name.NamespaceName);
        Assert.Equal("img", (string?)root.Attribute("role"));
        Assert.Equal("Mercado Pago", root.Elements().Single(e => e.Name.LocalName == "title").Value);

        string[] forbidden = ["script", "foreignObject", "iframe", "object", "embed", "image", "a", "animate", "set"];
        foreach (var element in root.DescendantsAndSelf())
        {
            Assert.DoesNotContain(element.Name.LocalName, forbidden);

            foreach (var attribute in element.Attributes())
            {
                Assert.False(
                    attribute.Name.LocalName.StartsWith("on", StringComparison.OrdinalIgnoreCase),
                    $"Event handler {attribute.Name.LocalName} is not allowed.");

                if (attribute.Name.LocalName.Equals("href", StringComparison.OrdinalIgnoreCase))
                {
                    Assert.StartsWith("#", attribute.Value);
                }

                var isNamespaceDeclaration = attribute.Name.LocalName == "xmlns"
                    || attribute.Name.NamespaceName == "http://www.w3.org/2000/xmlns/";
                if (!isNamespaceDeclaration)
                {
                    Assert.DoesNotContain("javascript:", attribute.Value, StringComparison.OrdinalIgnoreCase);
                    Assert.DoesNotContain("http:", attribute.Value, StringComparison.OrdinalIgnoreCase);
                    Assert.DoesNotContain("https:", attribute.Value, StringComparison.OrdinalIgnoreCase);
                    Assert.DoesNotContain("data:", attribute.Value, StringComparison.OrdinalIgnoreCase);
                }
            }
        }
    }
}
