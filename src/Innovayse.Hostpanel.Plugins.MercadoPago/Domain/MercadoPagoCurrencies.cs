namespace Innovayse.Hostpanel.Plugins.MercadoPago.Domain;

/// <summary>
/// The currencies this plugin charges in: the local currency of each country Mercado Pago operates in. A Mercado Pago
/// account sells in the currency of its own country, so the administrator picks the one that matches the account.
/// </summary>
internal static class MercadoPagoCurrencies
{
    /// <summary>The currencies offered in the <c>currency</c> setting.</summary>
    private static readonly MercadoPagoCurrency[] Supported =
    [
        new("ARS", "032", 2),
        new("BRL", "986", 2),
        new("CLP", "152", 0),
        new("COP", "170", 2),
        new("MXN", "484", 2),
        new("PEN", "604", 2),
        new("UYU", "858", 2),
    ];

    /// <summary>Finds a currency by its alphabetic code.</summary>
    /// <param name="alpha">The code, in any case; may be <see langword="null"/>.</param>
    /// <returns>The currency, or <see langword="null"/> when this plugin does not charge in it.</returns>
    public static MercadoPagoCurrency? FromAlpha(string? alpha)
    {
        return Supported.FirstOrDefault(c => string.Equals(c.Alpha, alpha, StringComparison.OrdinalIgnoreCase));
    }
}
