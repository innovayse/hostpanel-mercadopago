using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure.Dtos;

/// <summary>The body of a failed call; only the short error code is read, never the message.</summary>
/// <param name="Error">The error code, for example <c>bad_request</c>.</param>
internal sealed record MercadoPagoErrorWire([property: JsonPropertyName("error")] string? Error);
