using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure.Dtos;

/// <summary>The paging block of a search answer.</summary>
/// <param name="Total">How many payments match the search, on all pages.</param>
internal sealed record MercadoPagoPagingWire([property: JsonPropertyName("total")] long? Total);
