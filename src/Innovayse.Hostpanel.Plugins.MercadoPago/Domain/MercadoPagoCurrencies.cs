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

    /// <summary>
    /// Finds the currency an administrator typed in the <c>currency</c> setting. The operator's text may be loose, so
    /// the case is ignored.
    /// </summary>
    /// <param name="alpha">The code, in any case; may be <see langword="null"/>.</param>
    /// <returns>The currency, or <see langword="null"/> when this plugin does not charge in it.</returns>
    public static MercadoPagoCurrency? FromSetting(string? alpha)
    {
        return Supported.FirstOrDefault(c => string.Equals(c.Alpha, alpha, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Finds the currency Mercado Pago stated for a payment. The vendor's word is exact: <c>ars</c> is not <c>ARS</c>,
    /// so an answer that spells the code another way proves nothing.
    /// </summary>
    /// <param name="alpha">The code as Mercado Pago wrote it; may be <see langword="null"/>.</param>
    /// <returns>
    /// The currency, or <see langword="null"/> when the code is not exactly one this plugin charges in.
    /// </returns>
    public static MercadoPagoCurrency? FromVendor(string? alpha)
    {
        return Supported.FirstOrDefault(c => string.Equals(c.Alpha, alpha, StringComparison.Ordinal));
    }
}
