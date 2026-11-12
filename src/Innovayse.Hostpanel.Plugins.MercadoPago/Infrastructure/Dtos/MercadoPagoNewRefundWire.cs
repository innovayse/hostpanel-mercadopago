using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure.Dtos;

/// <summary>The body that creates a refund of a payment.</summary>
/// <param name="Amount">The amount to give back in the main unit of the currency, a JSON decimal number.</param>
internal sealed record MercadoPagoNewRefundWire([property: JsonPropertyName("amount")] decimal Amount);
