using Innovayse.Hostpanel.Plugins.MercadoPago.Domain;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Tests.Domain;

/// <summary>Fitting text into field limits.</summary>
public sealed class MercadoPagoTextTests
{
    /// <summary>A text that fits is returned as it is.</summary>
    [Fact]
    public void Limit_KeepsATextThatFits()
    {
        Assert.Equal("Invoice", MercadoPagoText.Limit("Invoice", 7));
    }

    /// <summary>A longer text is cut to its beginning.</summary>
    [Fact]
    public void Limit_CutsALongerText()
    {
        Assert.Equal("Inv", MercadoPagoText.Limit("Invoice", 3));
    }

    /// <summary>A cut never leaves half of a surrogate pair.</summary>
    [Fact]
    public void Limit_DoesNotSplitASurrogatePair()
    {
        Assert.Equal("a", MercadoPagoText.Limit("a\U0001F600b", 2));
    }

    /// <summary>A limit of zero or less is refused.</summary>
    /// <param name="maxLength">The limit.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Limit_RefusesANonPositiveLimit(int maxLength)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => MercadoPagoText.Limit("text", maxLength));
    }

    /// <summary>A short identifier of letters, digits, underscores and hyphens is kept as it is.</summary>
    /// <param name="text">The text.</param>
    [Theory]
    [InlineData("bad_request")]
    [InlineData("req-9")]
    [InlineData("2d6a4f1e-0b33-4e4c-9a55-1f0f8a7c9d10")]
    [InlineData("A")]
    public void AsIdentifier_KeepsAShortIdentifier(string text)
    {
        Assert.Equal(text, MercadoPagoText.AsIdentifier(text));
    }

    /// <summary>
    /// Anything that is not a short identifier is dropped whole: nothing, a line break that could forge a log line, a
    /// space, a punctuation mark, a non ASCII letter.
    /// </summary>
    /// <param name="text">The text.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("bad request")]
    [InlineData("bad\nINFO forged line")]
    [InlineData("bad\r\n")]
    [InlineData("bad.request")]
    [InlineData("<script>")]
    [InlineData("caf\u00e9")]
    public void AsIdentifier_DropsWhatIsNotAnIdentifier(string? text)
    {
        Assert.Null(MercadoPagoText.AsIdentifier(text));
    }

    /// <summary>The longest identifier is kept and one character more is dropped, not cut.</summary>
    [Fact]
    public void AsIdentifier_DropsATextLongerThanTheLimit()
    {
        var longest = new string('a', MercadoPagoText.MaxIdentifierLength);

        Assert.Equal(longest, MercadoPagoText.AsIdentifier(longest));
        Assert.Null(MercadoPagoText.AsIdentifier(longest + "a"));
    }
}
