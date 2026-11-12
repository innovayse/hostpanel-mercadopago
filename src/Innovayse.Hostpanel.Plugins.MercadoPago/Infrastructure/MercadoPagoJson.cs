using System.Globalization;
using System.Text.Json;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure;

/// <summary>
/// Reads the loosely typed members of Mercado Pago's answers. Ids and amounts are JSON numbers, and one number that
/// does not fit a .NET type must not make the whole answer unreadable: it reads as unknown, and the code that needs it
/// then fails closed.
/// </summary>
internal static class MercadoPagoJson
{
    /// <summary>
    /// How every JSON text this plugin reads or writes is handled: plain defaults. A property name is matched exactly,
    /// with its case, as the wire records spell it with <c>JsonPropertyName</c>, so a name in another case reads as a
    /// missing member and never as the member the plugin looks for.
    /// </summary>
    public static readonly JsonSerializerOptions Options = new();

    /// <summary>Reads an id, which Mercado Pago writes as a whole number or as text.</summary>
    /// <param name="element">The member; may be <see langword="null"/> when it was missing or <c>null</c>.</param>
    /// <returns>
    /// The id as text, or <see langword="null"/> when it is missing or neither a whole number nor text.
    /// </returns>
    public static string? ReadId(JsonElement? element)
    {
        return element switch
        {
            { ValueKind: JsonValueKind.String } text => text.GetString(),
            { ValueKind: JsonValueKind.Number } number => WholeNumber(number),
            _ => null,
        };
    }

    /// <summary>Reads an amount, which Mercado Pago writes as a JSON decimal number.</summary>
    /// <param name="element">The member; may be <see langword="null"/> when it was missing or <c>null</c>.</param>
    /// <returns>
    /// The exact decimal, or <see langword="null"/> when it is missing, not a number, or does not fit a decimal.
    /// </returns>
    public static decimal? ReadDecimal(JsonElement? element)
    {
        return element is { ValueKind: JsonValueKind.Number } number && number.TryGetDecimal(out var amount)
            ? amount
            : null;
    }

    /// <summary>Writes a JSON number as the text of its whole value.</summary>
    /// <param name="number">The number member.</param>
    /// <returns>The value as text, or <see langword="null"/> when it is not a whole number that fits 64 bits.</returns>
    private static string? WholeNumber(JsonElement number)
    {
        return number.TryGetInt64(out var id) ? id.ToString(CultureInfo.InvariantCulture) : null;
    }
}
