namespace Innovayse.Hostpanel.Plugins.MercadoPago.Domain;

/// <summary>
/// What the merchant chose for the checkout page of every payment: how long it stays payable, how long after that the
/// plugin still waits before it ends an order, which payment methods it leaves out, how many installments it offers
/// and how the payment is described and settled. Every member has already been checked, so the request builder only
/// writes them out.
/// </summary>
/// <param name="Lifetime">How long a checkout page stays payable after it is made.</param>
/// <param name="ExpiryGrace">
/// How long after its expiry a checkout page still counts as payable when an order is judged lost.
/// </param>
/// <param name="ExcludedPaymentTypes">
/// The ids of the payment types the page leaves out, for example <c>ticket</c>; empty leaves none out.
/// </param>
/// <param name="ExcludedPaymentMethods">
/// The ids of the payment methods the page leaves out, for example <c>visa</c>; empty leaves none out.
/// </param>
/// <param name="MaxInstallments">
/// The most installments the payer may choose, or <see langword="null"/> to leave it to Mercado Pago.
/// </param>
/// <param name="DefaultInstallments">
/// The number of installments the page preselects, or <see langword="null"/> to leave it to Mercado Pago.
/// </param>
/// <param name="StatementDescriptor">
/// The text on the payer's card statement, or <see langword="null"/> for the one saved in the Mercado Pago account.
/// </param>
/// <param name="BinaryMode">
/// <see langword="true"/> when a payment may only be approved or rejected at once, never left pending.
/// </param>
/// <param name="ExpireAtDueDate">
/// <see langword="true"/> when a checkout page of an invoice with a due date stops being payable at that date instead
/// of after <paramref name="Lifetime"/>.
/// </param>
internal sealed record MercadoPagoCheckoutSettings(
    TimeSpan Lifetime,
    TimeSpan ExpiryGrace,
    IReadOnlyList<string> ExcludedPaymentTypes,
    IReadOnlyList<string> ExcludedPaymentMethods,
    int? MaxInstallments,
    int? DefaultInstallments,
    string? StatementDescriptor,
    bool BinaryMode,
    bool ExpireAtDueDate)
{
    /// <summary>The checkout lifetime in hours used until the merchant picks another: seven days.</summary>
    public const int DefaultLifetimeHours = 168;

    /// <summary>The shortest checkout lifetime accepted, in hours.</summary>
    public const int MinLifetimeHours = 1;

    /// <summary>The longest checkout lifetime accepted, in hours; a conservative limit, thirty days.</summary>
    public const int MaxLifetimeHours = 720;

    /// <summary>
    /// The grace period in minutes used until the merchant picks another. A payer who opened the page just before it
    /// expired may still finish the payment, and the clock of this plugin and Mercado Pago's clock may differ by a
    /// little, so an order is declined only once the grace period has passed as well.
    /// </summary>
    public const int DefaultExpiryGraceMinutes = 60;

    /// <summary>The longest grace period accepted, in minutes; one day.</summary>
    public const int MaxExpiryGraceMinutes = 1440;

    /// <summary>The fewest installments Mercado Pago accepts.</summary>
    public const int MinInstallments = 1;

    /// <summary>The most installments Mercado Pago accepts, as its Checkout Pro documentation states.</summary>
    public const int MaxInstallmentsLimit = 36;

    /// <summary>The most characters of a statement descriptor; Mercado Pago allows sixteen.</summary>
    public const int MaxStatementDescriptorLength = 16;

    /// <summary>
    /// Works out the moment a new checkout page stops being payable: the due date of the invoice when the merchant asked
    /// for that and the date lies after the creation moment, otherwise the creation moment plus
    /// <see cref="Lifetime"/>. A due date further away than <see cref="MaxLifetimeHours"/> is held back to that limit,
    /// so no page lives longer than the plugin allows; the payer can start a new one.
    /// </summary>
    /// <param name="createdAt">The moment the preference is created.</param>
    /// <param name="dueAt">The due date of the invoice, or <see langword="null"/> when the host gave none.</param>
    /// <returns>The moment the page expires; always after <paramref name="createdAt"/>.</returns>
    public DateTimeOffset ExpiryOf(DateTimeOffset createdAt, DateTimeOffset? dueAt)
    {
        if (!ExpireAtDueDate || dueAt is not { } due || due <= createdAt)
        {
            return createdAt + Lifetime;
        }

        var latest = createdAt + TimeSpan.FromHours(MaxLifetimeHours);
        return due < latest ? due : latest;
    }
}
