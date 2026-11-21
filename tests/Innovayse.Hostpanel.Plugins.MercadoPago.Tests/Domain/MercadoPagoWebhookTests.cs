using Innovayse.Hostpanel.Plugins.MercadoPago.Domain;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Tests.Domain;

/// <summary>The address Mercado Pago is asked to send notifications to.</summary>
public sealed class MercadoPagoWebhookTests
{
    /// <summary>The route is appended to the callback base address of the host, whatever trailing slash it has.</summary>
    /// <param name="baseUrl">The callback base address.</param>
    [Theory]
    [InlineData("https://panel.example/api/plugins/mercadopago/callback")]
    [InlineData("https://panel.example/api/plugins/mercadopago/callback/")]
    [InlineData(" https://panel.example/api/plugins/mercadopago/callback ")]
    public void NotificationUrl_AppendsTheRoute(string baseUrl)
    {
        Assert.Equal(
            "https://panel.example/api/plugins/mercadopago/callback/webhook",
            MercadoPagoWebhook.NotificationUrl(baseUrl));
    }

    /// <summary>A missing base address, or one that is not an absolute https address, gives no notification address.</summary>
    /// <param name="baseUrl">The callback base address.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not a url")]
    [InlineData("/api/plugins/mercadopago/callback")]
    [InlineData("http://panel.example/api/plugins/mercadopago/callback")]
    public void NotificationUrl_WithoutAnHttpsBaseAddress_IsNull(string? baseUrl)
    {
        Assert.Null(MercadoPagoWebhook.NotificationUrl(baseUrl));
    }
}
