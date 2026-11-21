using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.MercadoPago.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Domain;

/// <summary>
/// What the plugin tells Mercado Pago about the payer so the checkout page can prefill it. Only what is certain is
/// sent: the email, the name as one text (a company name is never split into name and surname, which would be a guess),
/// and a Brazilian CPF. The phone is left out because Mercado Pago takes an area code and a number apart and the host
/// gives one unstructured text, and no other tax id is sent because its type depends on the country and has not been
/// confirmed. All of it is personal data and is never logged.
/// </summary>
/// <param name="Email">The email of the payer, or <see langword="null"/>.</param>
/// <param name="Name">The name of the payer, or <see langword="null"/>.</param>
/// <param name="Identification">The identification document of the payer, or <see langword="null"/>.</param>
internal sealed record MercadoPagoPayer(string? Email, string? Name, MercadoPagoIdentification? Identification)
{
    /// <summary>The ISO 3166 code of the country whose tax id is sent.</summary>
    public const string BrazilCountry = "BR";

    /// <summary>The number of digits of a CPF.</summary>
    public const int CpfDigits = 11;

    /// <summary>The longest name sent; Mercado Pago documents no limit, so a long text is cut here.</summary>
    public const int MaxNameLength = 250;

    /// <summary>Builds the payer from the payment instruction.</summary>
    /// <param name="instruction">The host's payment instruction.</param>
    /// <returns>The payer, or <see langword="null"/> when the host gave nothing the plugin sends.</returns>
    public static MercadoPagoPayer? From(PaymentInstruction instruction)
    {
        var email = Trimmed(instruction.PayerEmail);
        var name = Trimmed(instruction.PayerName);
        var payer = new MercadoPagoPayer(
            email,
            name is null ? null : MercadoPagoText.Limit(name, MaxNameLength),
            IdentificationOf(instruction));
        return payer.Email is null && payer.Name is null && payer.Identification is null ? null : payer;
    }

    /// <summary>Reads the CPF of a Brazilian payer.</summary>
    /// <param name="instruction">The host's payment instruction.</param>
    /// <returns>
    /// The identification, or <see langword="null"/> for another country or a tax id that is not a CPF.
    /// </returns>
    private static MercadoPagoIdentification? IdentificationOf(PaymentInstruction instruction)
    {
        if (!string.Equals(instruction.BillingCountry?.Trim(), BrazilCountry, StringComparison.OrdinalIgnoreCase)
            || instruction.ClientTaxId is null)
        {
            return null;
        }

        var digits = new string(instruction.ClientTaxId.Where(char.IsAsciiDigit).ToArray());
        return digits.Length == CpfDigits
            ? new MercadoPagoIdentification(MercadoPagoIdentificationType.Cpf, digits)
            : null;
    }

    /// <summary>Trims a text and turns a blank one into <see langword="null"/>.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The trimmed text, or <see langword="null"/>.</returns>
    private static string? Trimmed(string? text)
    {
        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }
}
