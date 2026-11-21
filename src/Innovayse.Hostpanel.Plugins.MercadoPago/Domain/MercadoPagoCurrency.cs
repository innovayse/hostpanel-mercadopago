namespace Innovayse.Hostpanel.Plugins.MercadoPago.Domain;

/// <summary>
/// One currency Mercado Pago settles in. How many decimals its minor unit sits below the main unit is the SDK's
/// <c>PluginMoney.GetMinorUnitDigits</c> of the numeric code, so the plugin keeps no table of it.
/// </summary>
/// <param name="Alpha">The alphabetic ISO 4217 code Mercado Pago uses, for example <c>ARS</c>.</param>
/// <param name="Numeric">The ISO 4217 numeric code the host uses, for example <c>032</c>.</param>
internal sealed record MercadoPagoCurrency(string Alpha, string Numeric);
