using Innovayse.Hostpanel.Plugins.MercadoPago.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Domain;

/// <summary>The account an access token belongs to, as far as the plugin needs to know it.</summary>
/// <param name="IsTestUser">
/// <see langword="true"/> when Mercado Pago marks the account as a test user, whose purchases move no real money.
/// </param>
internal sealed record MercadoPagoAccount(bool IsTestUser)
{
    /// <summary>
    /// Tells whether the account is the kind a mode works with: a test user in the test mode, an account that is not a
    /// test user in the live mode. An account that is not marked reads as a real one, so the test mode, which could
    /// otherwise take real money, is the one that fails closed.
    /// </summary>
    /// <param name="mode">The configured mode.</param>
    /// <returns><see langword="true"/> when the account suits the mode.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is not a defined mode.</exception>
    public bool SuitsMode(MercadoPagoMode mode)
    {
        return mode switch
        {
            MercadoPagoMode.Test => IsTestUser,
            MercadoPagoMode.Live => !IsTestUser,
            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "Not a Mercado Pago mode."),
        };
    }
}
