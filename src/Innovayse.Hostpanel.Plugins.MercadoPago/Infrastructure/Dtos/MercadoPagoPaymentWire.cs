using System.Text.Json;
using System.Text.Json.Serialization;
using Innovayse.Hostpanel.Plugins.MercadoPago.Domain;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure.Dtos;

/// <summary>A payment as the Payments API returns it, in a search result.</summary>
/// <param name="Id">The payment id, a whole number.</param>
/// <param name="Status">The status word, for example <c>approved</c>.</param>
/// <param name="ExternalReference">The reference the plugin gave the order.</param>
/// <param name="CurrencyId">The alphabetic currency code.</param>
/// <param name="TransactionAmount">The amount of the payment in the main unit, a JSON decimal number.</param>
/// <param name="TransactionAmountRefunded">The total refunded so far in the main unit, a JSON decimal number.</param>
/// <param name="LiveMode">Whether the payment was made with production credentials.</param>
internal sealed record MercadoPagoPaymentWire(
    [property: JsonPropertyName("id")] JsonElement? Id,
    [property: JsonPropertyName("status")] string? Status,
    [property: JsonPropertyName("external_reference")] string? ExternalReference,
    [property: JsonPropertyName("currency_id")] string? CurrencyId,
    [property: JsonPropertyName("transaction_amount")] JsonElement? TransactionAmount,
    [property: JsonPropertyName("transaction_amount_refunded")] JsonElement? TransactionAmountRefunded,
    [property: JsonPropertyName("live_mode")] bool? LiveMode)
{
    /// <summary>Converts the wire payment into the plugin's own payment.</summary>
    /// <returns>The payment.</returns>
    public MercadoPagoPayment ToDomain()
    {
        return new MercadoPagoPayment(
            MercadoPagoJson.ReadId(Id),
            Status,
            ExternalReference,
            CurrencyId,
            MercadoPagoJson.ReadDecimal(TransactionAmount),
            MercadoPagoJson.ReadDecimal(TransactionAmountRefunded),
            LiveMode);
    }
}
