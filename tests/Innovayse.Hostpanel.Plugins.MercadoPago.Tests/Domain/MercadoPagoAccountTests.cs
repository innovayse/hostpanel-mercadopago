using Innovayse.Hostpanel.Plugins.MercadoPago.Domain;
using Innovayse.Hostpanel.Plugins.MercadoPago.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Tests.Domain;

/// <summary>Which kind of account a mode works with.</summary>
public sealed class MercadoPagoAccountTests
{
    /// <summary>The test mode takes a test user and the live mode takes an account that is not one.</summary>
    /// <param name="isTestUser">Whether the account is marked as a test user.</param>
    /// <param name="mode">The name of the mode.</param>
    /// <param name="expected">Whether the account suits the mode.</param>
    [Theory]
    [InlineData(true, "Test", true)]
    [InlineData(false, "Test", false)]
    [InlineData(true, "Live", false)]
    [InlineData(false, "Live", true)]
    public void SuitsMode_MatchesATestUserToTheTestModeOnly(bool isTestUser, string mode, bool expected)
    {
        var account = new MercadoPagoAccount(isTestUser);

        Assert.Equal(expected, account.SuitsMode(Enum.Parse<MercadoPagoMode>(mode)));
    }

    /// <summary>A mode that is not defined is refused, not answered either way.</summary>
    [Fact]
    public void SuitsMode_RefusesAnUndefinedMode()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new MercadoPagoAccount(true).SuitsMode((MercadoPagoMode)0));
    }
}
