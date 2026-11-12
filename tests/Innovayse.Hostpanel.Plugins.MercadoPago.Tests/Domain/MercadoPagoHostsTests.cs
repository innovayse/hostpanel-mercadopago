using Innovayse.Hostpanel.Plugins.MercadoPago.Domain;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Tests.Domain;

/// <summary>The check that a checkout address is Mercado Pago's own before a payer is sent to it.</summary>
public sealed class MercadoPagoHostsTests
{
    /// <summary>An https address on a Mercado Pago domain or one of its subdomains is accepted.</summary>
    /// <param name="url">The address.</param>
    [Theory]
    [InlineData("https://www.mercadopago.com.ar/checkout/v1/redirect?pref_id=1-a")]
    [InlineData("https://mercadopago.com/checkout")]
    [InlineData("https://www.mercadopago.com.br/checkout")]
    [InlineData("https://www.mercadopago.cl/checkout")]
    [InlineData("https://www.mercadopago.com.co/checkout")]
    [InlineData("https://www.mercadopago.com.mx/checkout")]
    [InlineData("https://www.mercadopago.com.pe/checkout")]
    [InlineData("https://www.mercadopago.com.uy/checkout")]
    [InlineData("https://sandbox.mercadopago.com.ar/checkout")]
    [InlineData("https://WWW.MERCADOPAGO.COM.AR/checkout")]
    public void IsCheckoutUrl_AcceptsAMercadoPagoHttpsAddress(string url)
    {
        Assert.True(MercadoPagoHosts.IsCheckoutUrl(url));
    }

    /// <summary>
    /// A foreign host, a look-alike host, a clear-text address, an address with credentials and a missing one are
    /// refused, and so is anything that merely contains the Mercado Pago name.
    /// </summary>
    /// <param name="url">The address.</param>
    [Theory]
    [InlineData("https://evil.example/mercadopago.com")]
    [InlineData("https://mercadopago.com.evil.example/checkout")]
    [InlineData("https://notmercadopago.com/checkout")]
    [InlineData("https://mercadopago.example/checkout")]
    [InlineData("http://www.mercadopago.com.ar/checkout")]
    [InlineData("https://user:secret@www.mercadopago.com.ar/checkout")]
    [InlineData("/checkout/v1/redirect")]
    [InlineData("")]
    [InlineData(null)]
    public void IsCheckoutUrl_RefusesAnythingElse(string? url)
    {
        Assert.False(MercadoPagoHosts.IsCheckoutUrl(url));
    }
}
