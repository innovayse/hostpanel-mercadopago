namespace Innovayse.Hostpanel.Plugins.MercadoPago.Domain;

/// <summary>A checkout preference as the plugin understands it, free of any wire format.</summary>
/// <param name="Id">The preference id, or <see langword="null"/> when Mercado Pago named none.</param>
/// <param name="CheckoutUrl">
/// The hosted checkout page the payer is sent to, or <see langword="null"/> when Mercado Pago named none.
/// </param>
/// <param name="Expires">
/// <see langword="true"/> when the preference has an expiry, <see langword="null"/> when Mercado Pago did not say.
/// </param>
/// <param name="ExpiresAt">
/// The moment the preference stops being payable, or <see langword="null"/> when Mercado Pago named none.
/// </param>
internal sealed record MercadoPagoPreference(string? Id, string? CheckoutUrl, bool? Expires, DateTimeOffset? ExpiresAt)
{
    /// <summary>
    /// How long after its expiry a checkout page still counts as payable. A payer who opened the page just before it
    /// expired may still finish the payment, and the clock of this plugin and Mercado Pago's clock may differ by a
    /// little, so an order is declined only once the grace period has passed as well.
    /// </summary>
    public static readonly TimeSpan ExpiryGrace = TimeSpan.FromHours(1);

    /// <summary>
    /// Tells whether the checkout page can no longer be paid: its expiry and the <see cref="ExpiryGrace"/> after it
    /// have passed.
    /// </summary>
    /// <param name="now">The current moment.</param>
    /// <returns>
    /// <see langword="true"/> only when Mercado Pago says the preference expires and names a moment at least
    /// <see cref="ExpiryGrace"/> before <paramref name="now"/>; a missing field never counts as expired.
    /// </returns>
    public bool HasExpired(DateTimeOffset now)
    {
        return Expires == true && ExpiresAt is { } expiresAt && now - ExpiryGrace >= expiresAt;
    }
}
