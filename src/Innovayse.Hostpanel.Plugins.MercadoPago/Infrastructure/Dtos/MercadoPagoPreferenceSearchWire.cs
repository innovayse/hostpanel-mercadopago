using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure.Dtos;

/// <summary>The answer of the preference search: one page of preferences and the paging block.</summary>
/// <param name="Paging">How many preferences match, on all pages.</param>
/// <param name="Elements">The preferences of this page.</param>
internal sealed record MercadoPagoPreferenceSearchWire(
    [property: JsonPropertyName("paging")] MercadoPagoPagingWire? Paging,
    [property: JsonPropertyName("elements")] IReadOnlyList<MercadoPagoPreferenceWire>? Elements);
