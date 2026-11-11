namespace Innovayse.Hostpanel.Plugins.MercadoPago.Domain;

/// <summary>Fits free text into the length limits of Mercado Pago's fields.</summary>
internal static class MercadoPagoText
{
    /// <summary>
    /// Cuts a text to at most a number of UTF-16 characters, never in the middle of a surrogate pair.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="maxLength">The most characters the field takes; above zero.</param>
    /// <returns>The text itself when it fits, otherwise its beginning.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxLength"/> is zero or negative.</exception>
    public static string Limit(string text, int maxLength)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxLength);
        if (text.Length <= maxLength)
        {
            return text;
        }

        var length = char.IsHighSurrogate(text[maxLength - 1]) ? maxLength - 1 : maxLength;
        return text[..length];
    }
}
