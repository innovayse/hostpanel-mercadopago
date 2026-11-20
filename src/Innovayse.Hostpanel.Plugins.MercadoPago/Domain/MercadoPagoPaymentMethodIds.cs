namespace Innovayse.Hostpanel.Plugins.MercadoPago.Domain;

/// <summary>
/// Checks a list of Mercado Pago payment type or payment method ids, such as <c>ticket,atm</c> or <c>visa</c>, that the
/// checkout page is to leave out. Mercado Pago adds ids over time and they differ by country, so the plugin keeps no
/// list of them: it only requires each to be a plain identifier, and Mercado Pago refuses one it does not know.
/// </summary>
internal static class MercadoPagoPaymentMethodIds
{
    /// <summary>The most ids one list may hold; a conservative limit, because Mercado Pago documents none.</summary>
    public const int MaxIds = 30;

    /// <summary>The longest id; a conservative limit, because Mercado Pago documents none.</summary>
    public const int MaxIdLength = 40;

    /// <summary>The character that separates the ids in the setting.</summary>
    public const char Separator = ',';

    /// <summary>The punctuation an id may hold besides lower case letters and digits.</summary>
    private const char IdPunctuation = '_';

    /// <summary>Reads the setting into the list the request carries.</summary>
    /// <param name="raw">The setting as typed; may be <see langword="null"/>.</param>
    /// <param name="ids">The ids without the spaces around them; empty when the setting is empty.</param>
    /// <returns>
    /// <see langword="false"/> when an id is empty, is not lower case letters, digits and underscores, is too long or is
    /// repeated, or the list is too long; <see langword="true"/> otherwise, including for an empty setting.
    /// </returns>
    public static bool TryParse(string? raw, out IReadOnlyList<string> ids)
    {
        ids = [];
        if (string.IsNullOrWhiteSpace(raw))
        {
            return true;
        }

        var parsed = raw.Split(Separator, StringSplitOptions.TrimEntries);
        if (parsed.Length > MaxIds
            || !parsed.All(IsId)
            || parsed.Distinct(StringComparer.Ordinal).Count() != parsed.Length)
        {
            return false;
        }

        ids = parsed;
        return true;
    }

    /// <summary>Tells whether a text is one id.</summary>
    /// <param name="id">The id, already trimmed.</param>
    /// <returns>
    /// <see langword="true"/> for one to <see cref="MaxIdLength"/> lower case ASCII letters, digits or underscores.
    /// </returns>
    private static bool IsId(string id)
    {
        return id.Length is > 0 and <= MaxIdLength
            && id.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == IdPunctuation);
    }
}
