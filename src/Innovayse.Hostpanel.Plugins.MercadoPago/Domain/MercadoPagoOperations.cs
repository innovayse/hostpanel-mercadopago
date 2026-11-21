namespace Innovayse.Hostpanel.Plugins.MercadoPago.Domain;

/// <summary>
/// The names of the operations this plugin performs against Mercado Pago, written once so a log line, an exception
/// message and a caller agree on them.
/// </summary>
internal static class MercadoPagoOperations
{
    /// <summary>Creating the checkout preference the payer pays on.</summary>
    public const string CreatePreference = "create preference";

    /// <summary>Ending a checkout preference early by moving its expiry to now.</summary>
    public const string EndPreference = "end preference";

    /// <summary>Searching the checkout preferences made for one order.</summary>
    public const string SearchPreferences = "search preferences";

    /// <summary>Searching the payments made for one order.</summary>
    public const string SearchPayments = "search payments";

    /// <summary>Reading one payment by its id.</summary>
    public const string GetPayment = "get payment";

    /// <summary>Reading the account an access token belongs to.</summary>
    public const string ReadAccount = "read account";

    /// <summary>Creating a refund of a payment.</summary>
    public const string CreateRefund = "create refund";

    /// <summary>Listing the refunds already made against a payment.</summary>
    public const string ListRefunds = "list refunds";
}
