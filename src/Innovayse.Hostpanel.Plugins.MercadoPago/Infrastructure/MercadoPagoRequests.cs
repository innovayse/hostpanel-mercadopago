using System.Globalization;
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
    /// The format of a date in a preference: ISO 8601 with milliseconds and an offset, as the Preferences API shows it
    /// in its documentation.
    /// </summary>
    private const string DateFormat = "yyyy-MM-dd'T'HH:mm:ss.fffzzz";

    /// <summary>The body key of the items the payer buys.</summary>
    private const string ItemsKey = "items";

    /// <summary>The item key of its title.</summary>
    private const string TitleKey = "title";

    /// <summary>The item key of its quantity.</summary>
    private const string QuantityKey = "quantity";

    /// <summary>The item key of its currency code.</summary>
    private const string CurrencyIdKey = "currency_id";

    /// <summary>The item key of its price, a decimal number of the main unit.</summary>
    private const string UnitPriceKey = "unit_price";

    /// <summary>The body key of the reference that ties every payment of the checkout to the order.</summary>
    private const string ExternalReferenceKey = "external_reference";

    /// <summary>The body key of the return addresses.</summary>
    private const string BackUrlsKey = "back_urls";

    /// <summary>The return address key for an approved payment.</summary>
    private const string SuccessKey = "success";

    /// <summary>The return address key for a payment that is still pending.</summary>
    private const string PendingKey = "pending";

    /// <summary>The return address key for a payment that failed.</summary>
    private const string FailureKey = "failure";

    /// <summary>The body key that sends the payer back on their own.</summary>
    private const string AutoReturnKey = "auto_return";

    /// <summary>The body key that switches the expiry of the preference on.</summary>
    private const string ExpiresKey = "expires";

    /// <summary>The body key of the moment the preference becomes payable.</summary>
    private const string ExpirationDateFromKey = "expiration_date_from";

    /// <summary>The body key of the moment the preference stops being payable.</summary>
    private const string ExpirationDateToKey = "expiration_date_to";

    /// <summary>The refund body key of the amount to give back.</summary>
    private const string AmountKey = "amount";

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
        var item = new JsonObject
        {
            [TitleKey] = MercadoPagoText.Limit(title, MaxTitleLength),
            [QuantityKey] = SingleQuantity,
            [CurrencyIdKey] = currency.Alpha,
            [UnitPriceKey] = MercadoPagoAmounts.ToDecimal(instruction.AmountMinor, currency),
        };
        var backUrls = new JsonObject
        {
            [SuccessKey] = instruction.ReturnUrl,
            [PendingKey] = instruction.ReturnUrl,
            [FailureKey] = instruction.ReturnUrl,
        };
        var body = new JsonObject
        {
            [ItemsKey] = new JsonArray(item),
            [ExternalReferenceKey] = instruction.OrderNumber,
            [BackUrlsKey] = backUrls,
            [AutoReturnKey] = AutoReturnApproved,
            [ExpiresKey] = true,
            [ExpirationDateFromKey] = Format(createdAt),
            [ExpirationDateToKey] = Format(createdAt + PreferenceLifetime),
        };
        return body.ToJsonString();
    }

    /// <summary>Builds the refund body: the exact amount to give back.</summary>
    /// <param name="currency">The currency of the payment.</param>
    /// <param name="amountMinor">The amount to refund, in minor units.</param>
    /// <returns>The JSON body.</returns>
    public static string Refund(MercadoPagoCurrency currency, long amountMinor)
    {
        return new JsonObject { [AmountKey] = MercadoPagoAmounts.ToDecimal(amountMinor, currency) }.ToJsonString();
    }

    /// <summary>Writes a moment as the date text a preference takes.</summary>
    /// <param name="moment">The moment.</param>
    /// <returns>The text, for example <c>2026-11-12T10:00:00.000+00:00</c>.</returns>
    private static string Format(DateTimeOffset moment)
    {
        return moment.ToString(DateFormat, CultureInfo.InvariantCulture);
    }
}
