namespace Innovayse.Hostpanel.Plugins.MercadoPago.Domain;

/// <summary>One item of a checkout preference as the plugin decides it, in minor units.</summary>
/// <param name="Title">The title the payer sees, already cut to the limit.</param>
/// <param name="Quantity">How many units the item bills; a whole number of at least one.</param>
/// <param name="UnitAmountMinor">The price of one unit in minor units; above zero.</param>
internal sealed record MercadoPagoItem(string Title, int Quantity, long UnitAmountMinor);
