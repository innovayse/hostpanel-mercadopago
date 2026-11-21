using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure.Dtos;

/// <summary>The identification document of the payer in a checkout preference.</summary>
/// <param name="Type">The kind of document as Mercado Pago names it, for example <c>CPF</c>.</param>
/// <param name="Number">The digits of the document.</param>
internal sealed record MercadoPagoIdentificationWire(
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("number")] string Number);
