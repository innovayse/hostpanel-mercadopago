using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure.Dtos;

/// <summary>One entry of an exclusion list of a checkout preference: a payment type or a payment method.</summary>
/// <param name="Id">The id of the payment type or payment method, for example <c>ticket</c> or <c>visa</c>.</param>
internal sealed record MercadoPagoPaymentMethodIdWire([property: JsonPropertyName("id")] string Id);
