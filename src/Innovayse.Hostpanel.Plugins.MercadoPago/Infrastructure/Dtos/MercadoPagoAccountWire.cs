using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure.Dtos;

/// <summary>The account an access token belongs to, as the users API returns it; only the tags are read.</summary>
/// <param name="Tags">The labels Mercado Pago puts on the account, for example the one that marks a test user.</param>
internal sealed record MercadoPagoAccountWire([property: JsonPropertyName("tags")] IReadOnlyList<string>? Tags);
