namespace Innovayse.Hostpanel.Plugins.MercadoPago.Domain;

/// <summary>
/// The conversion between the host's integer minor units and Mercado Pago's decimal amounts. Mercado Pago writes an
/// amount as a JSON decimal number of the currency's main unit (<c>10.5</c> for 1050 centavos), so the conversion moves
/// the decimal point by the currency's exponent and nothing else. It never rounds: an amount that is not exactly a
/// whole number of minor units, is negative, or does not fit a <see cref="long"/> reads as unknown. It lives here so no
/// other place formats or parses an amount.
/// </summary>
internal static class MercadoPagoAmounts
{
    /// <summary>The base of the decimal point shift.</summary>
    private const decimal Ten = 10m;

    /// <summary>Writes an amount in minor units as the decimal Mercado Pago expects.</summary>
    /// <param name="amountMinor">The amount in the host's minor units; positive.</param>
    /// <param name="currency">The currency of the amount.</param>
    /// <returns>The amount in the main unit, for example <c>10.50</c> for 1050 centavos.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="amountMinor"/> is zero or negative.</exception>
    public static decimal ToDecimal(long amountMinor, MercadoPagoCurrency currency)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(amountMinor);
        return new decimal(amountMinor) / Factor(currency);
    }

    /// <summary>Reads Mercado Pago's decimal amount back into minor units.</summary>
    /// <param name="amount">The amount in the main unit; may be <see langword="null"/>.</param>
    /// <param name="currency">The currency of the amount.</param>
    /// <returns>
    /// The amount in minor units, or <see langword="null"/> when it is missing, negative, not exactly a whole number of
    /// minor units, or too large for a <see cref="long"/>.
    /// </returns>
    public static long? ToMinor(decimal? amount, MercadoPagoCurrency currency)
    {
        if (amount is not { } value || value < 0)
        {
            return null;
        }

        var factor = Factor(currency);

        // The bound is checked before the multiplication, so the product can never overflow.
        if (value > decimal.Divide(long.MaxValue, factor))
        {
            return null;
        }

        var scaled = value * factor;
        return scaled == decimal.Truncate(scaled) ? (long)scaled : null;
    }

    /// <summary>Gets the number the main unit is multiplied by to get the minor unit.</summary>
    /// <param name="currency">The currency.</param>
    /// <returns>One followed by as many zeros as the currency's exponent.</returns>
    private static decimal Factor(MercadoPagoCurrency currency)
    {
        var factor = 1m;
        for (var place = 0; place < currency.Exponent; place++)
        {
            factor *= Ten;
        }

        return factor;
    }
}
