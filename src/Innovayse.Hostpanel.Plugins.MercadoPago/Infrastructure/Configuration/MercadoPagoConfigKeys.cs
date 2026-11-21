namespace Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure.Configuration;

/// <summary>The setting keys of this plugin, exactly as <c>plugin.json</c> declares them.</summary>
internal static class MercadoPagoConfigKeys
{
    /// <summary>The mode, <c>test</c> or <c>live</c>.</summary>
    public const string Mode = "mode";

    /// <summary>The access token of a test user, used in test mode; stored encrypted by the host.</summary>
    public const string TestAccessToken = "test_access_token";

    /// <summary>The production access token, used in live mode; stored encrypted by the host.</summary>
    public const string LiveAccessToken = "live_access_token";

    /// <summary>The alphabetic ISO 4217 currency the plugin charges in.</summary>
    public const string Currency = "currency";

    /// <summary>How many hours a checkout page stays payable after it is made; empty means seven days.</summary>
    public const string CheckoutLifetimeHours = "checkout_lifetime_hours";

    /// <summary>
    /// How many minutes after its expiry a checkout page still counts as payable when an order is judged lost; empty
    /// means one hour.
    /// </summary>
    public const string ExpiryGraceMinutes = "expiry_grace_minutes";

    /// <summary>The payment type ids the checkout page leaves out, comma separated; empty leaves none out.</summary>
    public const string ExcludedPaymentTypes = "excluded_payment_types";

    /// <summary>The payment method ids the checkout page leaves out, comma separated; empty leaves none out.</summary>
    public const string ExcludedPaymentMethods = "excluded_payment_methods";

    /// <summary>The most installments the payer may choose; empty leaves it to Mercado Pago.</summary>
    public const string MaxInstallments = "max_installments";

    /// <summary>The number of installments the checkout page preselects; empty leaves it to Mercado Pago.</summary>
    public const string DefaultInstallments = "default_installments";

    /// <summary>The text on the payer's card statement; empty keeps the one saved in the Mercado Pago account.</summary>
    public const string StatementDescriptor = "statement_descriptor";

    /// <summary>
    /// Whether a payment may only be approved or rejected at once, <c>true</c> or <c>false</c>; empty means
    /// <c>false</c>.
    /// </summary>
    public const string BinaryMode = "binary_mode";

    /// <summary>
    /// Whether a checkout page of an invoice with a due date expires at that date, <c>true</c> or <c>false</c>; empty
    /// means <c>false</c>.
    /// </summary>
    public const string ExpireAtDueDate = "expire_at_due_date";

    /// <summary>
    /// The secret of the Mercado Pago application that signs its webhook notifications; stored encrypted by the host.
    /// Empty means the plugin asks for no notifications and refuses every one that arrives.
    /// </summary>
    public const string WebhookSecret = "webhook_secret";
}
