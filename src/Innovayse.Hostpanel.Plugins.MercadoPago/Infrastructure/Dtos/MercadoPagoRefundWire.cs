using System.Text.Json;
using System.Text.Json.Serialization;
using Innovayse.Hostpanel.Plugins.MercadoPago.Domain;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure.Dtos;

/// <summary>A refund as the Payments API returns it.</summary>
/// <param name="Id">The refund id, a whole number.</param>
/// <param name="Status">The status word, for example <c>approved</c>.</param>
internal sealed record MercadoPagoRefundWire(
    [property: JsonPropertyName("id")] JsonElement? Id,
    [property: JsonPropertyName("status")] string? Status)
{
    /// <summary>Converts the wire refund into the plugin's own refund.</summary>
    /// <returns>The refund.</returns>
    public MercadoPagoRefund ToDomain()
    {
        return new MercadoPagoRefund(MercadoPagoJson.ReadId(Id), Status);
    }
}
