using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure.Dtos;

/// <summary>The body that ends a checkout preference early by moving its expiry.</summary>
/// <param name="Expires">Whether the preference stops being payable at a date; always <see langword="true"/> here.</param>
/// <param name="ExpirationDateTo">The moment the preference stops being payable, an ISO 8601 date with offset.</param>
internal sealed record MercadoPagoPreferenceExpiryWire(
    [property: JsonPropertyName("expires")] bool Expires,
    [property: JsonPropertyName("expiration_date_to")] string ExpirationDateTo);
