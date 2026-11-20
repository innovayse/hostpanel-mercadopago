using Innovayse.Hostpanel.Plugins.MercadoPago.Domain;
using Innovayse.Hostpanel.Plugins.MercadoPago.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Tests.Domain;

/// <summary>The words of the mode setting and the relation between the two modes.</summary>
public sealed class MercadoPagoModesTests
{
    /// <summary>An empty setting means test, and the two words are read in any case.</summary>
    /// <param name="raw">The setting value.</param>
    /// <param name="expected">The name of the mode that is read.</param>
    [Theory]
    [InlineData(null, "test")]
    [InlineData("", "test")]
    [InlineData("test", "test")]
    [InlineData("TEST", "test")]
    [InlineData("live", "live")]
    [InlineData("Live", "live")]
    public void Parse_WithAKnownWord_ReturnsTheMode(string? raw, string expected)
    {
        var mode = MercadoPagoModes.Parse(raw);

        Assert.NotNull(mode);
        Assert.Equal(expected, MercadoPagoModes.NameOf(mode.Value));
    }

    /// <summary>Any other word is not a mode, so a typo never reaches real money.</summary>
    /// <param name="raw">The setting value.</param>
    [Theory]
    [InlineData("production")]
    [InlineData("sandbox")]
    [InlineData("li ve")]
    public void Parse_WithAnotherWord_ReturnsNull(string raw)
    {
        Assert.Null(MercadoPagoModes.Parse(raw));
    }

    /// <summary>A mode is written as the word the setting uses, and the other mode is the opposite one.</summary>
    [Fact]
    public void NameOf_AndOther_DescribeTheTwoModes()
    {
        Assert.Equal("test", MercadoPagoModes.NameOf(MercadoPagoMode.Test));
        Assert.Equal("live", MercadoPagoModes.NameOf(MercadoPagoMode.Live));
        Assert.Equal(MercadoPagoMode.Live, MercadoPagoModes.Other(MercadoPagoMode.Test));
        Assert.Equal(MercadoPagoMode.Test, MercadoPagoModes.Other(MercadoPagoMode.Live));
    }

    /// <summary>A value that is not a defined mode is refused, never guessed.</summary>
    [Fact]
    public void NameOf_AndOther_RefuseAnUndefinedMode()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => MercadoPagoModes.NameOf((MercadoPagoMode)0));
        Assert.Throws<ArgumentOutOfRangeException>(() => MercadoPagoModes.Other((MercadoPagoMode)0));
    }
}
