using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure.Dtos;

/// <summary>The payer of a checkout preference; every member is written only when it is known.</summary>
/// <param name="Email">The email of the payer, or null.</param>
/// <param name="Name">The name of the payer, or null.</param>
/// <param name="Identification">The identification document of the payer, or null.</param>
internal sealed record MercadoPagoPayerWire(
    [property: JsonPropertyName("email"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? Email,
    [property: JsonPropertyName("name"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? Name,
    [property: JsonPropertyName("identification"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    MercadoPagoIdentificationWire? Identification);
