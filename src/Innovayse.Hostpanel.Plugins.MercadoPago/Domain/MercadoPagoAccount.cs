namespace Innovayse.Hostpanel.Plugins.MercadoPago.Domain;

/// <summary>The account an access token belongs to, as far as the plugin needs to know it.</summary>
/// <param name="IsTestUser">
/// <see langword="true"/> when Mercado Pago marks the account as a test user, whose purchases move no real money.
/// </param>
internal sealed record MercadoPagoAccount(bool IsTestUser);
