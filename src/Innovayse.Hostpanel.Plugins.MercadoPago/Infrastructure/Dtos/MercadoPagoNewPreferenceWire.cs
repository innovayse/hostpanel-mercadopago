using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure.Dtos;

/// <summary>The body that creates a checkout preference.</summary>
/// <param name="Items">The items the payer buys.</param>
/// <param name="ExternalReference">The reference that ties every payment of the checkout to the order.</param>
/// <param name="BackUrls">The addresses the payer is sent back to.</param>
/// <param name="AutoReturn">The value that sends the payer back on their own, for example <c>approved</c>.</param>
/// <param name="Expires">Whether the preference stops being payable at a date.</param>
/// <param name="ExpirationDateFrom">The moment the preference becomes payable, an ISO 8601 date with offset.</param>
/// <param name="ExpirationDateTo">The moment the preference stops being payable, an ISO 8601 date with offset.</param>
/// <param name="PaymentMethods">The payment methods and installments the checkout page offers, or null to leave the account defaults.</param>
/// <param name="StatementDescriptor">The text on the payer's card statement, or null to leave the account default.</param>
/// <param name="BinaryMode">Whether a payment is only approved or rejected, never pending, or null to leave the account default.</param>
/// <param name="Payer">What is known of the payer, to prefill the checkout page, or null to send nothing.</param>
/// <param name="NotificationUrl">The https address Mercado Pago sends notifications to, or null to ask for none.</param>
internal sealed record MercadoPagoNewPreferenceWire(
    [property: JsonPropertyName("items")] IReadOnlyList<MercadoPagoItemWire> Items,
    [property: JsonPropertyName("external_reference")] string ExternalReference,
    [property: JsonPropertyName("back_urls")] MercadoPagoBackUrlsWire BackUrls,
    [property: JsonPropertyName("auto_return")] string AutoReturn,
    [property: JsonPropertyName("expires")] bool Expires,
    [property: JsonPropertyName("expiration_date_from")] string ExpirationDateFrom,
    [property: JsonPropertyName("expiration_date_to")] string ExpirationDateTo,
    [property: JsonPropertyName("payment_methods"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    MercadoPagoPaymentMethodsWire? PaymentMethods,
    [property: JsonPropertyName("statement_descriptor"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? StatementDescriptor,
    [property: JsonPropertyName("binary_mode"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    bool? BinaryMode,
    [property: JsonPropertyName("payer"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    MercadoPagoPayerWire? Payer,
    [property: JsonPropertyName("notification_url"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? NotificationUrl);
