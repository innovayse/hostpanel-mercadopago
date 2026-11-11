namespace Innovayse.Hostpanel.Plugins.MercadoPago.Domain;

/// <summary>Fits free text into the limits of Mercado Pago's fields and of what this plugin writes down.</summary>
internal static class MercadoPagoText
{
    /// <summary>
    /// The most characters a vendor code or request id may have to be written into a message or a log line.
    /// </summary>
    public const int MaxIdentifierLength = 64;

    /// <summary>The punctuation a vendor code or request id may hold besides letters and digits.</summary>
    private const string IdentifierPunctuation = "_-";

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

    /// <summary>
    /// Admits a short identifier that Mercado Pago sent (an error code, a request id) into a message or a log line.
    /// Only ASCII letters, digits, underscores and hyphens in 1 to <see cref="MaxIdentifierLength"/> characters pass;
    /// anything else (a line break that could forge a log line, a space, a long text, a non ASCII character) is dropped
    /// whole, never cut or cleaned, because it is not an identifier.
    /// </summary>
    /// <param name="text">The text as Mercado Pago sent it; may be <see langword="null"/>.</param>
    /// <returns>The text itself when it is an identifier, otherwise <see langword="null"/>.</returns>
    public static string? AsIdentifier(string? text)
    {
        if (string.IsNullOrEmpty(text)
            || text.Length > MaxIdentifierLength
            || !text.All(c => char.IsAsciiLetterOrDigit(c) || IdentifierPunctuation.Contains(c)))
        {
            return null;
        }

        return text;
    }
}
