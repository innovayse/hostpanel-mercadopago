namespace Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure;

/// <summary>The Mercado Pago endpoints this plugin calls, from the Checkout Pro and Payments documentation.</summary>
internal static class MercadoPagoEndpoints
{
    /// <summary>The host name of the API, for test credentials and production credentials alike.</summary>
    public const string Host = "api.mercadopago.com";

    /// <summary>The address every call is made to: the API host over https.</summary>
    public const string BaseAddress = "https://" + Host;

    /// <summary>The collection of checkout preferences: create one with a POST.</summary>
    public const string Preferences = "/checkout/preferences";

    /// <summary>
    /// The most results one search returns, which is far more than the attempts or pages one order can take.
    /// </summary>
    public const int MaxResultsPerSearch = 50;

    /// <summary>The account the access token belongs to: read with a GET.</summary>
    public const string Account = "/users/me";

    /// <summary>The search of payments: filter with a query.</summary>
    private const string PaymentSearch = "/v1/payments/search";

    /// <summary>The search of checkout preferences: filter with a query.</summary>
    private const string PreferenceSearch = "/checkout/preferences/search";

    /// <summary>The payments collection, below which a payment and its refunds live.</summary>
    private const string Payments = "/v1/payments";

    /// <summary>The refunds segment below a payment.</summary>
    private const string RefundsSegment = "refunds";

    /// <summary>The query key that narrows a search to one external reference.</summary>
    private const string ExternalReferenceKey = "external_reference";

    /// <summary>The query key that orders a search.</summary>
    private const string SortKey = "sort";

    /// <summary>The field a search is ordered by.</summary>
    private const string DateCreated = "date_created";

    /// <summary>The query key that sets the direction of the order.</summary>
    private const string CriteriaKey = "criteria";

    /// <summary>The direction of the order, newest first.</summary>
    private const string Descending = "desc";

    /// <summary>The query key that sets the page size of a search.</summary>
    private const string LimitKey = "limit";

    /// <summary>
    /// Gets the path and query that search the payments of one external reference, newest first, on one page.
    /// </summary>
    /// <param name="externalReference">The order reference; escaped so it can never change the query.</param>
    /// <returns>The path with its query.</returns>
    public static string PaymentsOf(string externalReference)
    {
        return $"{PaymentSearch}?{ExternalReferenceKey}={Uri.EscapeDataString(externalReference)}"
            + $"&{SortKey}={DateCreated}&{CriteriaKey}={Descending}&{LimitKey}={MaxResultsPerSearch}";
    }

    /// <summary>
    /// Gets the path and query that search the checkout preferences of one external reference, on one page.
    /// </summary>
    /// <param name="externalReference">The order reference; escaped so it can never change the query.</param>
    /// <returns>The path with its query.</returns>
    public static string PreferencesOf(string externalReference)
    {
        return $"{PreferenceSearch}?{ExternalReferenceKey}={Uri.EscapeDataString(externalReference)}"
            + $"&{LimitKey}={MaxResultsPerSearch}";
    }

    /// <summary>Gets the path of one checkout preference, which an update with a PUT changes.</summary>
    /// <param name="preferenceId">The preference id; escaped so it can never change the path.</param>
    /// <returns>The path.</returns>
    public static string PreferenceOf(string preferenceId)
    {
        return $"{Preferences}/{Uri.EscapeDataString(preferenceId)}";
    }

    /// <summary>Gets the path of one payment, which a GET reads.</summary>
    /// <param name="paymentId">The Mercado Pago payment id; escaped so it can never change the path.</param>
    /// <returns>The path.</returns>
    public static string PaymentOf(string paymentId)
    {
        return $"{Payments}/{Uri.EscapeDataString(paymentId)}";
    }

    /// <summary>Gets the path of the refunds of one payment.</summary>
    /// <param name="paymentId">The Mercado Pago payment id; escaped so it can never change the path.</param>
    /// <returns>The path.</returns>
    public static string RefundsOf(string paymentId)
    {
        return $"{Payments}/{Uri.EscapeDataString(paymentId)}/{RefundsSegment}";
    }
}
