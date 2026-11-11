using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure.Dtos;

/// <summary>The answer of the payment search: one page of payments and the paging block.</summary>
/// <param name="Paging">How many payments match, on all pages.</param>
/// <param name="Results">The payments of this page.</param>
internal sealed record MercadoPagoSearchWire(
    [property: JsonPropertyName("paging")] MercadoPagoPagingWire? Paging,
    [property: JsonPropertyName("results")] IReadOnlyList<MercadoPagoPaymentWire>? Results);
