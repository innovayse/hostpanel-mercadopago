using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure.Dtos;

/// <summary>A checkout preference as the Preferences API returns it.</summary>
/// <param name="Id">The preference id.</param>
/// <param name="InitPoint">The hosted checkout page the payer is sent to.</param>
/// <param name="Expires">Whether the preference stops being payable at a date.</param>
/// <param name="ExpirationDateTo">The moment the preference stops being payable, an ISO 8601 date with offset.</param>
internal sealed record MercadoPagoPreferenceWire(
    [property: JsonPropertyName("id")] string? Id,
    [property: JsonPropertyName("init_point")] string? InitPoint,
    [property: JsonPropertyName("expires")] bool? Expires,
    [property: JsonPropertyName("expiration_date_to")] DateTimeOffset? ExpirationDateTo);
