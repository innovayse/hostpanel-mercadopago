using System.Globalization;
using System.Text.Json;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.MercadoPago.Domain;
using Innovayse.Hostpanel.Plugins.MercadoPago.Domain.Enums;
using Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure.Dtos;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure;

/// <summary>Builds the JSON bodies this plugin sends to Mercado Pago, from the typed wire records.</summary>
internal static class MercadoPagoRequests
{
    /// <summary>
    /// The value that sends the payer back to the return address on their own once the payment is approved.
    /// </summary>
    private const string AutoReturnApproved = "approved";

    /// <summary>
    /// The format of a date in a preference: ISO 8601 with milliseconds and an offset, as the Preferences API shows it
    /// in its documentation.
    /// </summary>
    private const string DateFormat = "yyyy-MM-dd'T'HH:mm:ss.fffzzz";

    /// <summary>
    /// Builds the create-preference body: the items the invoice is billed as (see <see cref="MercadoPagoItems"/>) in the
    /// configured currency, the order number as the external reference that ties every payment of the checkout to the
    /// order, the return address for every outcome, and an expiry (see
    /// <see cref="MercadoPagoCheckoutSettings.ExpiryOf"/>), which is what lets an order that nobody paid end instead of
    /// staying open for ever. The merchant's choices of payment methods, installments, statement descriptor and binary
    /// mode, what is known of the payer, and the notification address are written only when they were set.
    /// </summary>
    /// <param name="instruction">The host's payment instruction.</param>
    /// <param name="currency">The currency of the amount.</param>
    /// <param name="createdAt">The moment the preference is created.</param>
    /// <param name="checkout">The merchant's checkout settings.</param>
    /// <param name="notificationUrl">The address Mercado Pago sends notifications to, or <see langword="null"/>.</param>
    /// <returns>The JSON body.</returns>
    public static string CreatePreference(
        PaymentInstruction instruction,
        MercadoPagoCurrency currency,
        DateTimeOffset createdAt,
        MercadoPagoCheckoutSettings checkout,
        string? notificationUrl = null)
    {
        var items = MercadoPagoItems.From(instruction)
            .Select(item => new MercadoPagoItemWire(
                item.Title,
                item.Quantity,
                currency.Alpha,
                MercadoPagoAmounts.ToDecimal(item.UnitAmountMinor, currency)))
            .ToList();
        var returnUrl = instruction.ReturnUrl;
        var body = new MercadoPagoNewPreferenceWire(
            items,
            instruction.OrderNumber,
            new MercadoPagoBackUrlsWire(returnUrl, returnUrl, returnUrl),
            AutoReturnApproved,
            true,
            Format(createdAt),
            Format(checkout.ExpiryOf(createdAt, instruction.DueAt)),
            PaymentMethodsOf(checkout),
            checkout.StatementDescriptor,
            checkout.BinaryMode ? true : null,
            PayerOf(MercadoPagoPayer.From(instruction)),
            notificationUrl);
        return JsonSerializer.Serialize(body, MercadoPagoJson.Options);
    }

    /// <summary>
    /// Builds the body that ends a preference early: it expires at the given moment, so the payer can no longer pay on
    /// its page.
    /// </summary>
    /// <param name="endsAt">The moment the preference stops being payable.</param>
    /// <returns>The JSON body.</returns>
    public static string EndPreference(DateTimeOffset endsAt)
    {
        return JsonSerializer.Serialize(
            new MercadoPagoPreferenceExpiryWire(true, Format(endsAt)), MercadoPagoJson.Options);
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

    /// <summary>Builds the <c>payer</c> member from what the plugin knows of the payer.</summary>
    /// <param name="payer">The payer, or <see langword="null"/> when nothing is known.</param>
    /// <returns>The member, or <see langword="null"/> so it is left out.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The kind of identification has no name on the wire.</exception>
    private static MercadoPagoPayerWire? PayerOf(MercadoPagoPayer? payer)
    {
        if (payer is null)
        {
            return null;
        }

        var identification = payer.Identification is { } document
            ? new MercadoPagoIdentificationWire(IdentificationTypeName(document.Type), document.Number)
            : null;
        return new MercadoPagoPayerWire(payer.Email, payer.Name, identification);
    }

    /// <summary>Gets the name Mercado Pago gives a kind of identification.</summary>
    /// <param name="type">The kind.</param>
    /// <returns>The wire name.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="type"/> is not a defined kind.</exception>
    private static string IdentificationTypeName(MercadoPagoIdentificationType type)
    {
        return type switch
        {
            MercadoPagoIdentificationType.Cpf => "CPF",
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Not a payer identification type."),
        };
    }

    /// <summary>Builds the <c>payment_methods</c> member from the merchant's choices.</summary>
    /// <param name="checkout">The merchant's checkout settings.</param>
    /// <returns>The member, or <see langword="null"/> when the merchant chose nothing for it.</returns>
    private static MercadoPagoPaymentMethodsWire? PaymentMethodsOf(MercadoPagoCheckoutSettings checkout)
    {
        if (checkout.ExcludedPaymentTypes.Count == 0
            && checkout.ExcludedPaymentMethods.Count == 0
            && checkout.MaxInstallments is null
            && checkout.DefaultInstallments is null)
        {
            return null;
        }

        return new MercadoPagoPaymentMethodsWire(
            IdsOf(checkout.ExcludedPaymentMethods),
            IdsOf(checkout.ExcludedPaymentTypes),
            checkout.MaxInstallments,
            checkout.DefaultInstallments);
    }

    /// <summary>Turns a list of ids into the entries of an exclusion list.</summary>
    /// <param name="ids">The ids.</param>
    /// <returns>The entries, or <see langword="null"/> for an empty list so the member is left out.</returns>
    private static List<MercadoPagoPaymentMethodIdWire>? IdsOf(IReadOnlyList<string> ids)
    {
        return ids.Count == 0 ? null : ids.Select(id => new MercadoPagoPaymentMethodIdWire(id)).ToList();
    }

    /// <summary>Writes a moment as the date text a preference takes.</summary>
    /// <param name="moment">The moment.</param>
    /// <returns>The text, for example <c>2026-11-12T10:00:00.000+00:00</c>.</returns>
    private static string Format(DateTimeOffset moment)
    {
        return moment.ToString(DateFormat, CultureInfo.InvariantCulture);
    }
}
