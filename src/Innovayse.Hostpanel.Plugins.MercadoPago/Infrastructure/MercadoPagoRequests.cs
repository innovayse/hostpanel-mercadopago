using System.Text.Json.Nodes;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.MercadoPago.Domain;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure;

/// <summary>Builds the JSON bodies this plugin sends to Mercado Pago.</summary>
internal static class MercadoPagoRequests
{
    /// <summary>The only quantity of the item: an invoice is one thing, so the item asks for exactly one.</summary>
    private const int SingleQuantity = 1;

    /// <summary>
    /// The value that sends the payer back to the return address on their own once the payment is approved.
    /// </summary>
    private const string AutoReturnApproved = "approved";

    /// <summary>The prefix of the title given to the item of an invoice that has no description.</summary>
    private const string InvoiceTitlePrefix = "Invoice ";

    /// <summary>The longest item title this plugin sends; a longer text is cut here.</summary>
    private const int MaxTitleLength = 250;

    /// <summary>
    /// Builds the create-preference body: one item of quantity one in the configured currency, the order number as the
    /// external reference that ties every payment of the checkout to the order, and the return address for every
    /// outcome.
    /// </summary>
    /// <param name="instruction">The host's payment instruction.</param>
    /// <param name="currency">The currency of the amount.</param>
    /// <returns>The JSON body.</returns>
    public static string CreatePreference(PaymentInstruction instruction, MercadoPagoCurrency currency)
    {
        var title = string.IsNullOrWhiteSpace(instruction.Description)
            ? InvoiceTitlePrefix + instruction.OrderNumber
            : instruction.Description.Trim();
        var item = new JsonObject
        {
            ["title"] = MercadoPagoText.Limit(title, MaxTitleLength),
            ["quantity"] = SingleQuantity,
            ["currency_id"] = currency.Alpha,
            ["unit_price"] = MercadoPagoAmounts.ToDecimal(instruction.AmountMinor, currency),
        };
        var backUrls = new JsonObject
        {
            ["success"] = instruction.ReturnUrl,
            ["pending"] = instruction.ReturnUrl,
            ["failure"] = instruction.ReturnUrl,
        };
        var body = new JsonObject
        {
            ["items"] = new JsonArray(item),
            ["external_reference"] = instruction.OrderNumber,
            ["back_urls"] = backUrls,
            ["auto_return"] = AutoReturnApproved,
        };
        return body.ToJsonString();
    }

    /// <summary>Builds the refund body: the exact amount to give back.</summary>
    /// <param name="currency">The currency of the payment.</param>
    /// <param name="amountMinor">The amount to refund, in minor units.</param>
    /// <returns>The JSON body.</returns>
    public static string Refund(MercadoPagoCurrency currency, long amountMinor)
    {
        return new JsonObject { ["amount"] = MercadoPagoAmounts.ToDecimal(amountMinor, currency) }.ToJsonString();
    }
}
