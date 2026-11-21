using System.Globalization;
using Hostpanel.Sdk.Plugins.Payment;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Domain;

/// <summary>
/// The conversion between the host's integer minor units and Mercado Pago's decimal amounts. Mercado Pago writes an
/// amount as a JSON decimal number of the currency's main unit (<c>10.5</c> for 1050 centavos), which the plugin reads as
/// a <see cref="decimal"/>. The arithmetic and the minor unit digits of the currency are the SDK's
/// <see cref="PluginMoney"/>; what stays here is the step Mercado Pago needs on top of it, a <see cref="decimal"/> for
/// the wire and a refusal that answers <see langword="null"/> instead of throwing for an amount the vendor reported. It
/// never rounds: an amount that is not exactly a whole number of minor units, is negative, or does not fit a
/// <see cref="long"/> reads as unknown. It lives here so no other place formats or parses an amount.
/// </summary>
internal static class MercadoPagoAmounts
{
    /// <summary>Writes an amount in minor units as the decimal Mercado Pago expects.</summary>
    /// <param name="amountMinor">The amount in the host's minor units; positive.</param>
    /// <param name="currency">The currency of the amount.</param>
    /// <returns>The amount in the main unit, for example <c>10.50</c> for 1050 centavos.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="amountMinor"/> is zero or negative.</exception>
    public static decimal ToDecimal(long amountMinor, MercadoPagoCurrency currency)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(amountMinor);
        var text = PluginMoney.ToDecimalText(amountMinor, currency.Numeric);
        return decimal.Parse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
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

        try
        {
            return PluginMoney.ToMinorUnits(value.ToString(CultureInfo.InvariantCulture), currency.Numeric);
        }
        catch (Exception ex) when (ex is FormatException or OverflowException)
        {
            // A fraction below the minor unit, or an amount beyond a long: unknown, never rounded or wrapped.
            return null;
        }
    }
}
