using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure.Dtos;

/// <summary>One item of a checkout preference, as the Preferences API takes it.</summary>
/// <param name="Title">The title the payer sees.</param>
/// <param name="Quantity">How many of the item the payer buys.</param>
/// <param name="CurrencyId">The alphabetic currency code.</param>
/// <param name="UnitPrice">The price of one item in the main unit of the currency, a JSON decimal number.</param>
internal sealed record MercadoPagoItemWire(
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("quantity")] int Quantity,
    [property: JsonPropertyName("currency_id")] string CurrencyId,
    [property: JsonPropertyName("unit_price")] decimal UnitPrice);
