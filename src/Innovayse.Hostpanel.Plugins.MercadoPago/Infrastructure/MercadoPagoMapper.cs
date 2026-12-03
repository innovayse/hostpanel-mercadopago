using Innovayse.Hostpanel.Plugins.MercadoPago.Domain;
using Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure.Dtos;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure;

/// <summary>
/// The one place that turns Mercado Pago's wire records into the plugin's own types. The wire records hold the vendor's
/// shapes and nothing else; every status word is read here, once, so no Domain type parses text again.
/// </summary>
internal static class MercadoPagoMapper
{
    /// <summary>The tag Mercado Pago puts on the account of a test user.</summary>
    private const string TestUserTag = "test_user";

    /// <summary>Converts the wire payment into the plugin's own payment.</summary>
    /// <param name="wire">The payment as Mercado Pago wrote it.</param>
    /// <returns>The payment.</returns>
    public static MercadoPagoPayment ToDomain(MercadoPagoPaymentWire wire)
    {
        return new MercadoPagoPayment(
            MercadoPagoJson.ReadId(wire.Id),
            MercadoPagoText.AsIdentifier(wire.Status),
            MercadoPagoStatusWords.ReadPayment(wire.Status),
            wire.ExternalReference,
            wire.CurrencyId,
            MercadoPagoJson.ReadDecimal(wire.TransactionAmount),
            MercadoPagoJson.ReadDecimal(wire.TransactionAmountRefunded),
            wire.LiveMode,
            MercadoPagoText.AsIdentifier(wire.StatusDetail));
    }

    /// <summary>Converts the wire preference into the plugin's own preference.</summary>
    /// <param name="wire">The preference as Mercado Pago wrote it.</param>
    /// <returns>The preference.</returns>
    public static MercadoPagoPreference ToDomain(MercadoPagoPreferenceWire wire)
    {
        return new MercadoPagoPreference(wire.Id, wire.InitPoint, wire.Expires, wire.ExpirationDateTo);
    }

    /// <summary>Converts the wire refund into the plugin's own refund.</summary>
    /// <param name="wire">The refund as Mercado Pago wrote it.</param>
    /// <returns>The refund.</returns>
    public static MercadoPagoRefund ToDomain(MercadoPagoRefundWire wire)
    {
        return new MercadoPagoRefund(
            MercadoPagoJson.ReadId(wire.Id),
            MercadoPagoStatusWords.ReadRefund(wire.Status),
            MercadoPagoJson.ReadDecimal(wire.Amount));
    }

    /// <summary>Converts the wire account into the plugin's own account.</summary>
    /// <param name="wire">The account as Mercado Pago wrote it.</param>
    /// <returns>The account; a test user only when the tag is there, so a missing tag fails closed.</returns>
    public static MercadoPagoAccount ToDomain(MercadoPagoAccountWire wire)
    {
        return new MercadoPagoAccount(wire.Tags?.Contains(TestUserTag) == true);
    }
}
