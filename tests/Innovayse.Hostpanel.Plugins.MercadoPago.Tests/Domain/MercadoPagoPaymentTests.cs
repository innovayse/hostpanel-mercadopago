using Innovayse.Hostpanel.Plugins.MercadoPago.Domain;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Tests.Domain;

/// <summary>Whether a payment attempt can still end in money.</summary>
public sealed class MercadoPagoPaymentTests
{
    /// <summary>Builds a payment with a status word and nothing else of note.</summary>
    /// <param name="status">The status word.</param>
    /// <returns>The payment.</returns>
    private static MercadoPagoPayment Payment(string? status)
    {
        return new MercadoPagoPayment(
            "1",
            status,
            MercadoPagoStatusWords.ReadPayment(status),
            "INV-1",
            "ARS",
            1m,
            0m,
            false);
    }

    /// <summary>A rejected, cancelled or charged back payment is closed: the attempt cannot end in money.</summary>
    /// <param name="status">The status word.</param>
    [Theory]
    [InlineData("rejected")]
    [InlineData("cancelled")]
    [InlineData("charged_back")]
    public void IsClosed_IsTrueForAFinishedFailedAttempt(string status)
    {
        Assert.True(Payment(status).IsClosed());
    }

    /// <summary>
    /// A payment that may still end in money is not closed, and neither is one in a state this plugin does not know.
    /// </summary>
    /// <param name="status">The status word.</param>
    [Theory]
    [InlineData("pending")]
    [InlineData("in_process")]
    [InlineData("in_mediation")]
    [InlineData("authorized")]
    [InlineData("approved")]
    [InlineData("refunded")]
    [InlineData("something_new")]
    [InlineData(null)]
    public void IsClosed_IsFalseForAnAttemptThatCanStillEndInMoney(string? status)
    {
        Assert.False(Payment(status).IsClosed());
    }
}
