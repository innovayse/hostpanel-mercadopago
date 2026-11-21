using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.MercadoPago.Domain;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Tests.Domain;

/// <summary>The items of a preference: invoice lines only when they add up exactly to the invoice.</summary>
public sealed class MercadoPagoItemsTests
{
    /// <summary>Builds an instruction of an amount with the given lines.</summary>
    /// <param name="amountMinor">The invoice amount in minor units.</param>
    /// <param name="lines">The invoice lines, or <see langword="null"/> for none.</param>
    /// <returns>The instruction.</returns>
    private static PaymentInstruction Instruction(long amountMinor, params PaymentInvoiceLine[]? lines)
    {
        return new PaymentInstruction("INV-1", amountMinor, "https://panel.example/i/1", "Hosting", null)
        {
            Lines = lines,
        };
    }

    /// <summary>With no lines the invoice is one item of quantity one, titled by its description.</summary>
    [Fact]
    public void From_WithoutLines_IsOneItemForTheInvoice()
    {
        var item = Assert.Single(MercadoPagoItems.From(Instruction(1050)));

        Assert.Equal(new MercadoPagoItem("Hosting", 1, 1050), item);
    }

    /// <summary>A blank description gives the invoice number as the title, and a long one is cut.</summary>
    [Fact]
    public void From_TitlesTheSingleItemByTheDescriptionOrTheOrderNumber()
    {
        var blank = new PaymentInstruction("INV-7", 100, "https://panel.example/i/1", " ", null);
        var longText = new PaymentInstruction("INV-7", 100, "https://panel.example/i/1", new string('a', 300), null);

        Assert.Equal("Invoice INV-7", Assert.Single(MercadoPagoItems.From(blank)).Title);
        Assert.Equal(MercadoPagoItems.MaxTitleLength, Assert.Single(MercadoPagoItems.From(longText)).Title.Length);
    }

    /// <summary>Lines that add up to the amount become the items, each with its own quantity and price.</summary>
    [Fact]
    public void From_WithLinesThatAddUp_UsesTheLines()
    {
        var items = MercadoPagoItems.From(
            Instruction(
                1500,
                new PaymentInvoiceLine(" Plan ", 2, 500),
                new PaymentInvoiceLine("Domain", 1, 500)));

        Assert.Equal(
            new[] { new MercadoPagoItem("Plan", 2, 500), new MercadoPagoItem("Domain", 1, 500) },
            items.ToArray());
    }

    /// <summary>
    /// Lines that cannot be sent as they are fall back to one item for the whole invoice: a fraction of a unit, a
    /// quantity below one, a price that is not positive, a blank description, a sum that differs from the amount and a
    /// sum that is too large.
    /// </summary>
    /// <param name="scenario">The name of the scenario.</param>
    [Theory]
    [InlineData("fractional quantity")]
    [InlineData("quantity below one")]
    [InlineData("zero price")]
    [InlineData("negative price")]
    [InlineData("blank description")]
    [InlineData("sum below the amount")]
    [InlineData("sum above the amount")]
    [InlineData("overflowing line")]
    [InlineData("empty list")]
    public void From_WithLinesThatCannotBeUsed_FallsBackToOneItem(string scenario)
    {
        var instruction = scenario switch
        {
            "fractional quantity" => Instruction(1250, new PaymentInvoiceLine("Hours", 2.5m, 500)),
            "quantity below one" => Instruction(250, new PaymentInvoiceLine("Hours", 0.5m, 500)),
            "zero price" => Instruction(1000, new PaymentInvoiceLine("A", 1, 1000), new PaymentInvoiceLine("B", 1, 0)),
            "negative price" => Instruction(
                1000,
                new PaymentInvoiceLine("A", 1, 1500),
                new PaymentInvoiceLine("Credit", 1, -500)),
            "blank description" => Instruction(500, new PaymentInvoiceLine(" ", 1, 500)),
            "sum below the amount" => Instruction(1000, new PaymentInvoiceLine("A", 1, 900)),
            "sum above the amount" => Instruction(1000, new PaymentInvoiceLine("A", 2, 600)),
            "overflowing line" => Instruction(1000, new PaymentInvoiceLine("A", int.MaxValue, long.MaxValue)),
            "empty list" => Instruction(1000),
            _ => throw new ArgumentOutOfRangeException(nameof(scenario), scenario, "Not a scenario of this test."),
        };

        var item = Assert.Single(MercadoPagoItems.From(instruction));

        Assert.Equal(new MercadoPagoItem("Hosting", 1, instruction.AmountMinor), item);
    }

    /// <summary>More lines than the cap are sent as one item, and exactly the cap is still sent as lines.</summary>
    [Fact]
    public void From_CapsTheNumberOfLines()
    {
        PaymentInvoiceLine[] Lines(int count)
        {
            return Enumerable.Range(1, count).Select(i => new PaymentInvoiceLine($"Line {i}", 1, 100)).ToArray();
        }

        var atCap = MercadoPagoItems.From(
            Instruction(100L * MercadoPagoItems.MaxLines, Lines(MercadoPagoItems.MaxLines)));
        var overCap = MercadoPagoItems.From(
            Instruction(100L * (MercadoPagoItems.MaxLines + 1), Lines(MercadoPagoItems.MaxLines + 1)));

        Assert.Equal(MercadoPagoItems.MaxLines, atCap.Count);
        Assert.Single(overCap);
    }
}
