using System.Globalization;
using System.Text.Json;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.MercadoPago.Domain;
using Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure.Dtos;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure;

/// <summary>Builds the JSON bodies this plugin sends to Mercado Pago, from the typed wire records.</summary>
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
    /// The format of a date in a preference: ISO 8601 with milliseconds and an offset, as the Preferences API shows it
    /// in its documentation.
    /// </summary>
    private const string DateFormat = "yyyy-MM-dd'T'HH:mm:ss.fffzzz";

    /// <summary>
    /// How long a checkout page stays payable. After it the payer can no longer pay, which is what lets an order that
    /// nobody paid end instead of staying open for ever.
    /// </summary>
    public static readonly TimeSpan PreferenceLifetime = TimeSpan.FromDays(7);

    /// <summary>
    /// Builds the create-preference body: one item of quantity one in the configured currency, the order number as the
    /// external reference that ties every payment of the checkout to the order, the return address for every outcome,
    /// and an expiry <see cref="PreferenceLifetime"/> after the creation.
    /// </summary>
    /// <param name="instruction">The host's payment instruction.</param>
    /// <param name="currency">The currency of the amount.</param>
    /// <param name="createdAt">The moment the preference is created.</param>
    /// <returns>The JSON body.</returns>
    public static string CreatePreference(
        PaymentInstruction instruction,
        MercadoPagoCurrency currency,
        DateTimeOffset createdAt)
    {
        var title = string.IsNullOrWhiteSpace(instruction.Description)
            ? InvoiceTitlePrefix + instruction.OrderNumber
            : instruction.Description.Trim();
        var item = new MercadoPagoItemWire(
            MercadoPagoText.Limit(title, MaxTitleLength),
            SingleQuantity,
            currency.Alpha,
            MercadoPagoAmounts.ToDecimal(instruction.AmountMinor, currency));
        var returnUrl = instruction.ReturnUrl;
        var body = new MercadoPagoNewPreferenceWire(
            [item],
            instruction.OrderNumber,
            new MercadoPagoBackUrlsWire(returnUrl, returnUrl, returnUrl),
            AutoReturnApproved,
            true,
            Format(createdAt),
            Format(createdAt + PreferenceLifetime));
        return JsonSerializer.Serialize(body, MercadoPagoJson.Options);
    }

    /// <summary>Builds the refund body: the exact amount to give back.</summary>
    /// <param name="currency">The currency of the payment.</param>
    /// <param name="amountMinor">The amount to refund, in minor units.</param>
    /// <returns>The JSON body.</returns>
    public static string Refund(MercadoPagoCurrency currency, long amountMinor)
    {
        var body = new MercadoPagoNewRefundWire(MercadoPagoAmounts.ToDecimal(amountMinor, currency));
        return JsonSerializer.Serialize(body, MercadoPagoJson.Options);
    }

    /// <summary>Writes a moment as the date text a preference takes.</summary>
    /// <param name="moment">The moment.</param>
    /// <returns>The text, for example <c>2026-11-12T10:00:00.000+00:00</c>.</returns>
    private static string Format(DateTimeOffset moment)
    {
        return moment.ToString(DateFormat, CultureInfo.InvariantCulture);
    }
}
