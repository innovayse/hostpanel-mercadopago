using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure.Dtos;

/// <summary>
/// The answer of the preference search: one page of preferences with the total at the top level, not in a paging block
/// (the shape of the page type <c>MPElementsResourcesPage</c> of Mercado Pago's official Java SDK). The answer also
/// carries the offset of the next page, which is not read: the total alone says whether the page is complete.
/// </summary>
/// <param name="Total">How many preferences match the search, on all pages.</param>
/// <param name="Elements">The preferences of this page; an entry may be <see langword="null"/> in a bad answer.</param>
internal sealed record MercadoPagoPreferenceSearchWire(
    [property: JsonPropertyName("total")] long? Total,
    [property: JsonPropertyName("elements")] IReadOnlyList<MercadoPagoPreferenceWire?>? Elements);
