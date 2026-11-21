using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.MercadoPago.Domain;
using Innovayse.Hostpanel.Plugins.MercadoPago.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Tests.Domain;

/// <summary>What the plugin tells Mercado Pago about the payer.</summary>
public sealed class MercadoPagoPayerTests
{
    /// <summary>Builds an instruction with the given payer details.</summary>
    /// <param name="email">The payer's email.</param>
    /// <param name="name">The payer's name.</param>
    /// <param name="country">The billing country.</param>
    /// <param name="taxId">The tax id.</param>
    /// <returns>The instruction.</returns>
    private static PaymentInstruction Instruction(
        string? email = null,
        string? name = null,
        string? country = null,
        string? taxId = null)
    {
        return new PaymentInstruction("INV-1", 100, "https://panel.example/i/1", "Hosting", null, PayerEmail: email)
        {
            PayerName = name,
            BillingCountry = country,
            ClientTaxId = taxId,
        };
    }

    /// <summary>When the host gave nothing, there is no payer.</summary>
    [Fact]
    public void From_WithNothingKnown_IsNull()
    {
        Assert.Null(MercadoPagoPayer.From(Instruction()));
        Assert.Null(MercadoPagoPayer.From(Instruction(email: " ", name: "", country: "BR", taxId: "abc")));
    }

    /// <summary>The email and the name are sent trimmed, the name whole, and a long name is cut.</summary>
    [Fact]
    public void From_SendsTheEmailAndTheWholeName()
    {
        var payer = MercadoPagoPayer.From(Instruction(email: " a@b.example ", name: " Ana Maria Silva "));

        Assert.Equal(new MercadoPagoPayer("a@b.example", "Ana Maria Silva", null), payer);
        Assert.Equal(
            MercadoPagoPayer.MaxNameLength,
            MercadoPagoPayer.From(Instruction(name: new string('n', 400)))!.Name!.Length);
    }

    /// <summary>A Brazilian tax id of eleven digits is a CPF, with its punctuation stripped.</summary>
    /// <param name="country">The billing country, in any case.</param>
    [Theory]
    [InlineData("BR")]
    [InlineData("br")]
    [InlineData(" Br ")]
    public void From_ForABrazilianCpf_SendsTheDigits(string country)
    {
        var payer = MercadoPagoPayer.From(Instruction(country: country, taxId: "191.191.191-00"));

        Assert.Equal(
            new MercadoPagoIdentification(MercadoPagoIdentificationType.Cpf, "19119119100"),
            payer!.Identification);
    }

    /// <summary>
    /// No identification is sent for another country, for a tax id that is not eleven digits (a CNPJ included, whose
    /// type is not confirmed), or without a country.
    /// </summary>
    /// <param name="country">The billing country.</param>
    /// <param name="taxId">The tax id.</param>
    [Theory]
    [InlineData("AR", "19119119100")]
    [InlineData(null, "19119119100")]
    [InlineData("BR", "11.222.333/0001-81")]
    [InlineData("BR", "1911911910")]
    [InlineData("BR", "")]
    public void From_ForAnythingElse_SendsNoIdentification(string? country, string taxId)
    {
        var payer = MercadoPagoPayer.From(Instruction(email: "a@b.example", country: country, taxId: taxId));

        Assert.Null(payer!.Identification);
    }
}
