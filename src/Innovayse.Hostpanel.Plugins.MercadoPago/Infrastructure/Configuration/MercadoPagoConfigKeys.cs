namespace Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure.Configuration;

/// <summary>The setting keys of this plugin, exactly as <c>plugin.json</c> declares them.</summary>
internal static class MercadoPagoConfigKeys
{
    /// <summary>The mode, <c>test</c> or <c>live</c>.</summary>
    public const string Mode = "mode";

    /// <summary>The access token of a test user, used in test mode; stored encrypted by the host.</summary>
    public const string TestAccessToken = "test_access_token";

    /// <summary>The production access token, used in live mode; stored encrypted by the host.</summary>
    public const string LiveAccessToken = "live_access_token";

    /// <summary>The alphabetic ISO 4217 currency the plugin charges in.</summary>
    public const string Currency = "currency";
}
