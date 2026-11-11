namespace Innovayse.Hostpanel.Plugins.MercadoPago.Domain;

/// <summary>
/// The names of the operations this plugin performs against Mercado Pago, written once so a log line, an exception
/// message and a caller agree on them.
/// </summary>
internal static class MercadoPagoOperations
{
    /// <summary>Creating the checkout preference the payer pays on.</summary>
    public const string CreatePreference = "create preference";

    /// <summary>Searching the payments made for one order.</summary>
    public const string SearchPayments = "search payments";

    /// <summary>Creating a refund of a payment.</summary>
    public const string CreateRefund = "create refund";
}
