using System.Text.Json;
using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure.Dtos;

/// <summary>A refund as the Payments API returns it.</summary>
/// <param name="Id">The refund id, a whole number.</param>
/// <param name="Status">The status word, for example <c>approved</c>.</param>
/// <param name="Amount">The amount refunded in the main unit, a JSON decimal number.</param>
internal sealed record MercadoPagoRefundWire(
    [property: JsonPropertyName("id")] JsonElement? Id,
    [property: JsonPropertyName("status")] string? Status,
    [property: JsonPropertyName("amount")] JsonElement? Amount);
