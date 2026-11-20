using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure.Dtos;

/// <summary>
/// The <c>payment_methods</c> member of a checkout preference: what the checkout page leaves out and how many
/// installments it offers. A member that is <see langword="null"/> is left out, so Mercado Pago keeps its own.
/// </summary>
/// <param name="ExcludedPaymentMethods">The payment methods left out, or <see langword="null"/> for none.</param>
/// <param name="ExcludedPaymentTypes">The payment types left out, or <see langword="null"/> for none.</param>
/// <param name="Installments">The most installments the payer may choose, or <see langword="null"/>.</param>
/// <param name="DefaultInstallments">The installments the page preselects, or <see langword="null"/>.</param>
internal sealed record MercadoPagoPaymentMethodsWire(
    [property: JsonPropertyName("excluded_payment_methods"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<MercadoPagoPaymentMethodIdWire>? ExcludedPaymentMethods,
    [property: JsonPropertyName("excluded_payment_types"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<MercadoPagoPaymentMethodIdWire>? ExcludedPaymentTypes,
    [property: JsonPropertyName("installments"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    int? Installments,
    [property: JsonPropertyName("default_installments"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    int? DefaultInstallments);
