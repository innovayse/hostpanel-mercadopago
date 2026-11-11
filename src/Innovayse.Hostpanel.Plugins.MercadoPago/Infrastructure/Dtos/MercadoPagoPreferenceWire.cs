using System.Text.Json.Serialization;
using Innovayse.Hostpanel.Plugins.MercadoPago.Domain;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure.Dtos;

/// <summary>A checkout preference as the Preferences API returns it.</summary>
/// <param name="Id">The preference id.</param>
/// <param name="InitPoint">The hosted checkout page the payer is sent to.</param>
internal sealed record MercadoPagoPreferenceWire(
    [property: JsonPropertyName("id")] string? Id,
    [property: JsonPropertyName("init_point")] string? InitPoint)
{
    /// <summary>Converts the wire preference into the plugin's own preference.</summary>
    /// <returns>The preference.</returns>
    public MercadoPagoPreference ToDomain()
    {
        return new MercadoPagoPreference(Id, InitPoint);
    }
}
