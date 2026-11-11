namespace Innovayse.Hostpanel.Plugins.MercadoPago.Domain;

/// <summary>A checkout preference as the plugin understands it, free of any wire format.</summary>
/// <param name="Id">The preference id, or <see langword="null"/> when Mercado Pago named none.</param>
/// <param name="CheckoutUrl">
/// The hosted checkout page the payer is sent to, or <see langword="null"/> when Mercado Pago named none.
/// </param>
internal sealed record MercadoPagoPreference(string? Id, string? CheckoutUrl);
