using Innovayse.Hostpanel.Plugins.MercadoPago.Domain;
using Innovayse.Hostpanel.Plugins.MercadoPago.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Tests.Domain;

/// <summary>The access token check: the shape of a bearer token, and the kind each mode accepts.</summary>
public sealed class MercadoPagoAccessTokensTests
{
    /// <summary>
    /// Only letters, digits and the punctuation of a bearer token pass; anything else is refused before a header is
    /// built, so the HTTP stack never sees it.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <param name="expected">Whether it is well formed.</param>
    [Theory]
    [InlineData("TEST-1.2_3~4+5/6=", true)]
    [InlineData("", false)]
    [InlineData("has space", false)]
    [InlineData("line\nbreak", false)]
    [InlineData("tab\there", false)]
    [InlineData("töken", false)]
    public void IsWellFormed_AcceptsOnlyBearerCharacters(string token, bool expected)
    {
        Assert.Equal(expected, MercadoPagoAccessTokens.IsWellFormed(token));
    }

    /// <summary>
    /// The test mode takes test credentials and a token that looks like a production one; the second is proven a test
    /// user's only by the account read, which is asked for separately.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <param name="expected">Whether the test mode accepts it.</param>
    [Theory]
    [InlineData("TEST-123", true)]
    [InlineData("APP_USR-123", true)]
    [InlineData("live-123", false)]
    [InlineData("test-123", false)]
    [InlineData(" TEST-123", false)]
    public void Suits_InTestMode_AcceptsTestCredentialsAndTestUserTokens(string token, bool expected)
    {
        Assert.Equal(expected, MercadoPagoAccessTokens.Suits(MercadoPagoMode.Test, token));
    }

    /// <summary>
    /// The live mode takes only a production token: test credentials are never sent as production ones.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <param name="expected">Whether the live mode accepts it.</param>
    [Theory]
    [InlineData("APP_USR-123", true)]
    [InlineData("TEST-123", false)]
    [InlineData("app_usr-123", false)]
    [InlineData("", false)]
    public void Suits_InLiveMode_AcceptsOnlyAProductionToken(string token, bool expected)
    {
        Assert.Equal(expected, MercadoPagoAccessTokens.Suits(MercadoPagoMode.Live, token));
    }

    /// <summary>A token with the right prefix but a character a header cannot carry is refused in both modes.</summary>
    [Fact]
    public void Suits_RefusesAMalformedToken_InBothModes()
    {
        Assert.False(MercadoPagoAccessTokens.Suits(MercadoPagoMode.Test, "TEST-12 3"));
        Assert.False(MercadoPagoAccessTokens.Suits(MercadoPagoMode.Live, "APP_USR-12\n3"));
    }

    /// <summary>
    /// Only a production-looking token in the test mode needs the account to prove it belongs to a test user: test
    /// credentials never do, and neither does anything in the live mode.
    /// </summary>
    /// <param name="mode">The mode.</param>
    /// <param name="token">The token.</param>
    /// <param name="expected">Whether the account must be asked.</param>
    [Theory]
    [InlineData("Test", "APP_USR-123", true)]
    [InlineData("Test", "TEST-123", false)]
    [InlineData("Live", "APP_USR-123", false)]
    [InlineData("Live", "TEST-123", false)]
    public void NeedsAccountProof_IsTrueOnlyForAProductionLookingTokenInTestMode(
        string mode,
        string token,
        bool expected)
    {
        Assert.Equal(expected, MercadoPagoAccessTokens.NeedsAccountProof(Enum.Parse<MercadoPagoMode>(mode), token));
    }

    /// <summary>A mode that is not defined suits nothing.</summary>
    [Fact]
    public void Suits_RefusesAnUndefinedMode()
    {
        Assert.False(MercadoPagoAccessTokens.Suits((MercadoPagoMode)0, "APP_USR-123"));
    }
}
