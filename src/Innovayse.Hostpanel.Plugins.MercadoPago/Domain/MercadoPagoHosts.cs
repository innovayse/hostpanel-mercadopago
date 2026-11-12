using System.Diagnostics.CodeAnalysis;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Domain;

/// <summary>
/// Recognises checkout addresses that belong to Mercado Pago, so a plugin never redirects a payer to a foreign one.
/// </summary>
internal static class MercadoPagoHosts
{
    /// <summary>
    /// The registrable domains Mercado Pago serves its checkout from, one per country it operates in.
    /// </summary>
    private static readonly string[] Domains =
    [
        "mercadopago.com",
        "mercadopago.com.ar",
        "mercadopago.com.br",
        "mercadopago.cl",
        "mercadopago.com.co",
        "mercadopago.com.mx",
        "mercadopago.com.pe",
        "mercadopago.com.uy",
    ];

    /// <summary>
    /// Tells whether an address is an <c>https</c> URL on a Mercado Pago domain or one of its subdomains, with no user
    /// name or password in it.
    /// </summary>
    /// <param name="url">
    /// The address to check; may be <see langword="null"/>, which is never a Mercado Pago address.
    /// </param>
    /// <returns><see langword="true"/> when it is a Mercado Pago https address.</returns>
    public static bool IsCheckoutUrl([NotNullWhen(true)] string? url)
    {
        return Uri.TryCreate(url, UriKind.Absolute, out var uri)
            && uri.Scheme == Uri.UriSchemeHttps
            && string.IsNullOrEmpty(uri.UserInfo)
            && Domains.Any(domain => uri.Host.Equals(domain, StringComparison.OrdinalIgnoreCase)
                || uri.Host.EndsWith("." + domain, StringComparison.OrdinalIgnoreCase));
    }
}
