namespace Innovayse.Hostpanel.Plugins.MercadoPago.Domain;

/// <summary>One currency Mercado Pago settles in.</summary>
/// <param name="Alpha">The alphabetic ISO 4217 code Mercado Pago uses, for example <c>ARS</c>.</param>
/// <param name="Numeric">The ISO 4217 numeric code the host uses, for example <c>032</c>.</param>
/// <param name="Exponent">
/// How many decimal places the currency's minor unit sits below its main unit: 2 for centavos.
/// </param>
internal sealed record MercadoPagoCurrency(string Alpha, string Numeric, int Exponent);
