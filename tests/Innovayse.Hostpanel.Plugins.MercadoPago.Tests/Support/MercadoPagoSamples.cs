using Innovayse.Hostpanel.Plugins.MercadoPago.Domain;
using Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure.Configuration;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Tests.Support;

/// <summary>
/// Synthetic Mercado Pago answers: shaped like the documented ones, holding no real account, payer or key.
/// </summary>
internal static class MercadoPagoSamples
{
    /// <summary>The order number, which is the external reference and the gateway order id.</summary>
    public const string OrderReference = "INV-1001";

    /// <summary>The payment id as text.</summary>
    public const string PaymentId = "1234567890";

    /// <summary>The refund id as text.</summary>
    public const string RefundId = "99887766";

    /// <summary>The checkout address of the sample preference.</summary>
    public const string CheckoutUrl = "https://www.mercadopago.com.ar/checkout/v1/redirect?pref_id=100-abc";

    /// <summary>The path of the preferences collection.</summary>
    public const string PreferencesPath = "/checkout/preferences";

    /// <summary>The header that carries the idempotency key of a refund.</summary>
    public const string IdempotencyHeader = "X-Idempotency-Key";

    /// <summary>A moment after the test clock, when a checkout page is still payable.</summary>
    public const string FutureExpiry = "2026-11-19T10:00:00.000+00:00";

    /// <summary>A moment before the test clock, further back than the grace period: the page is gone.</summary>
    public const string PastExpiry = "2026-11-05T10:00:00.000+00:00";

    /// <summary>A moment before the test clock but inside the grace period, when a page may still be paid.</summary>
    public const string JustExpired = "2026-11-12T09:30:00.000+00:00";

    /// <summary>The path of the account read.</summary>
    public const string AccountPath = "/users/me";

    /// <summary>The path of the preference search.</summary>
    public const string PreferenceSearchPath = "/checkout/preferences/search";

    /// <summary>The path of the sample preference, which ending it with a PUT goes to.</summary>
    public const string PreferenceOfPath = "/checkout/preferences/100-abc";

    /// <summary>The path of the payment search.</summary>
    public const string SearchPath = "/v1/payments/search";

    /// <summary>The path of the sample payment, which a read by id goes to.</summary>
    public const string PaymentPath = "/v1/payments/1234567890";

    /// <summary>The path of the refunds of the sample payment.</summary>
    public const string RefundsPath = "/v1/payments/1234567890/refunds";

    /// <summary>The moment every test starts at: 2026-11-12 at ten o'clock UTC.</summary>
    public static readonly DateTimeOffset Instant = new(2026, 11, 12, 10, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// Gets the checkout settings of a merchant who chose nothing, as the settings reader answers for empty settings.
    /// </summary>
    public static MercadoPagoCheckoutSettings DefaultCheckout { get; } =
        new MercadoPagoSettingsReader(_ => null).Checkout();

    /// <summary>Builds the answer to a created preference.</summary>
    /// <param name="initPoint">The checkout address.</param>
    /// <param name="id">The preference id, as a JSON value.</param>
    /// <returns>The JSON body.</returns>
    public static string Preference(string initPoint = CheckoutUrl, string id = "\"100-abc\"")
    {
        return $$"""
            {"id":{{id}},"init_point":"{{initPoint}}","sandbox_init_point":"https://sandbox.mercadopago.com.ar/x"}
            """;
    }

    /// <summary>Builds the answer to an account read.</summary>
    /// <param name="tags">The tags of the account.</param>
    /// <returns>The JSON body.</returns>
    public static string Account(params string[] tags)
    {
        var list = string.Join(",", tags.Select(tag => $"\"{tag}\""));
        return $"{{\"id\":1,\"tags\":[{list}]}}";
    }

    /// <summary>Builds one preference of a preference search.</summary>
    /// <param name="expiresAt">
    /// The expiry date text, or <see langword="null"/> for a preference that never expires.
    /// </param>
    /// <returns>The JSON object.</returns>
    public static string PreferenceEntry(string? expiresAt)
    {
        var expiry = expiresAt is null
            ? "\"expires\":false,\"expiration_date_to\":null"
            : $"\"expires\":true,\"expiration_date_to\":\"{expiresAt}\"";
        return $"{{\"id\":\"100-abc\",{expiry}}}";
    }

    /// <summary>Builds the answer to a preference search.</summary>
    /// <param name="preferences">The preferences of the page, as JSON objects.</param>
    /// <returns>The JSON body, whose total equals the number of preferences given.</returns>
    public static string PreferenceSearch(params string[] preferences)
    {
        var elements = string.Join(",", preferences);
        return $$"""
            {"total":{{preferences.Length}},"next_offset":{{preferences.Length}},"elements":[{{elements}}]}
            """;
    }

    /// <summary>Builds one refund of a refund list.</summary>
    /// <param name="id">The refund id, as a JSON value.</param>
    /// <param name="status">The status word.</param>
    /// <param name="amount">The amount, as a JSON value.</param>
    /// <returns>The JSON object.</returns>
    public static string RefundEntry(string id = RefundId, string status = "approved", string amount = "4.00")
    {
        return $$"""
            {"id":{{id}},"payment_id":{{PaymentId}},"amount":{{amount}},"status":"{{status}}"}
            """;
    }

    /// <summary>Builds the answer to a refund list.</summary>
    /// <param name="refunds">The refunds, as JSON objects.</param>
    /// <returns>The JSON body, an array.</returns>
    public static string RefundList(params string[] refunds)
    {
        return "[" + string.Join(",", refunds) + "]";
    }

    /// <summary>Builds one payment of a search.</summary>
    /// <param name="status">The status word.</param>
    /// <param name="reference">The external reference.</param>
    /// <param name="currency">The currency code.</param>
    /// <param name="amount">The amount, as a JSON value.</param>
    /// <param name="refunded">The refunded total, as a JSON value.</param>
    /// <param name="liveMode">The live mode flag, as a JSON value.</param>
    /// <param name="id">The payment id, as a JSON value.</param>
    /// <param name="statusDetail">The <c>status_detail</c> text.</param>
    /// <returns>The JSON object.</returns>
    public static string Payment(
        string status = "approved",
        string reference = OrderReference,
        string currency = "ARS",
        string amount = "10.50",
        string refunded = "0",
        string liveMode = "false",
        string id = PaymentId,
        string statusDetail = "accredited")
    {
        return $$"""
            {"id":{{id}},"status":"{{status}}","status_detail":"{{statusDetail}}","external_reference":"{{reference}}","currency_id":"{{currency}}",
            "transaction_amount":{{amount}},"transaction_amount_refunded":{{refunded}},"live_mode":{{liveMode}}}
            """;
    }

    /// <summary>Builds the answer to a payment search.</summary>
    /// <param name="payments">The payments of the page, as JSON objects.</param>
    /// <returns>The JSON body, whose total equals the number of payments given.</returns>
    public static string Search(params string[] payments)
    {
        return Search(payments.Length, payments);
    }

    /// <summary>Builds the answer to a payment search that holds more payments than the page shows.</summary>
    /// <param name="total">The total the paging block states.</param>
    /// <param name="payments">The payments of the page, as JSON objects.</param>
    /// <returns>The JSON body.</returns>
    public static string Search(int total, params string[] payments)
    {
        var results = string.Join(",", payments);
        return $$"""
            {"paging":{"total":{{total}},"limit":50,"offset":0},"results":[{{results}}]}
            """;
    }

    /// <summary>Builds the answer to a created refund.</summary>
    /// <param name="status">The status word.</param>
    /// <returns>The JSON body.</returns>
    public static string Refund(string status = "approved")
    {
        return $$"""
            {"id":{{RefundId}},"payment_id":{{PaymentId}},"amount":4,"status":"{{status}}"}
            """;
    }

    /// <summary>Builds the body of a failed call.</summary>
    /// <param name="error">The error code.</param>
    /// <param name="message">A message that must never reach an exception or a log line.</param>
    /// <returns>The JSON body.</returns>
    public static string Error(string error = "bad_request", string message = "secret detail of the vendor")
    {
        return $$"""
            {"message":"{{message}}","error":"{{error}}","status":400,"cause":[]}
            """;
    }
}
