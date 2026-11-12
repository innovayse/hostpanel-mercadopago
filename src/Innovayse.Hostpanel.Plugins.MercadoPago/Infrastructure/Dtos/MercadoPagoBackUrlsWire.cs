using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure.Dtos;

/// <summary>The addresses the payer is sent back to after the checkout, as the Preferences API takes them.</summary>
/// <param name="Success">The address for an approved payment.</param>
/// <param name="Pending">The address for a payment that is still pending.</param>
/// <param name="Failure">The address for a payment that failed.</param>
internal sealed record MercadoPagoBackUrlsWire(
    [property: JsonPropertyName("success")] string Success,
    [property: JsonPropertyName("pending")] string Pending,
    [property: JsonPropertyName("failure")] string Failure);
