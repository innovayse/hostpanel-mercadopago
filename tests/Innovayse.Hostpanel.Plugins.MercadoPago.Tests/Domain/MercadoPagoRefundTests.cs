using Innovayse.Hostpanel.Plugins.MercadoPago.Domain;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Tests.Domain;

/// <summary>Which refunds moved money, and whether one is the refund of an asked amount.</summary>
public sealed class MercadoPagoRefundTests
{
    /// <summary>The currency of the sample refunds.</summary>
    private static readonly MercadoPagoCurrency Pesos = new("ARS", "032", 2);

    /// <summary>Builds a refund from a status word and an amount.</summary>
    /// <param name="status">The status word.</param>
    /// <param name="amount">The amount in the main unit.</param>
    /// <returns>The refund.</returns>
    private static MercadoPagoRefund Refund(string? status, decimal? amount = 4.00m)
    {
        return new MercadoPagoRefund("99", MercadoPagoStatusWords.ReadRefund(status), amount);
    }

    /// <summary>Only an approved refund or one in process has moved money back.</summary>
    /// <param name="status">The status word.</param>
    /// <param name="expected">Whether the refund counts as accepted.</param>
    [Theory]
    [InlineData("approved", true)]
    [InlineData("in_process", true)]
    [InlineData("rejected", false)]
    [InlineData("cancelled", false)]
    [InlineData("APPROVED", false)]
    [InlineData("something_new", false)]
    [InlineData(null, false)]
    public void IsAccepted_IsTrueOnlyForApprovedAndInProcess(string? status, bool expected)
    {
        Assert.Equal(expected, Refund(status).IsAccepted());
    }

    /// <summary>An accepted refund of exactly the asked amount is the one.</summary>
    [Fact]
    public void IsAcceptedOf_IsTrue_ForAnAcceptedRefundOfTheExactAmount()
    {
        Assert.True(Refund("approved").IsAcceptedOf(400, Pesos));
    }

    /// <summary>
    /// A different amount, a fraction of a minor unit, an unreadable amount or a refund that did not happen is not the
    /// refund that was asked for.
    /// </summary>
    /// <param name="status">The status word.</param>
    /// <param name="amount">The amount in the main unit; <see langword="null"/> for an unreadable one.</param>
    [Theory]
    [InlineData("approved", 4.01)]
    [InlineData("approved", 4.005)]
    [InlineData("approved", null)]
    [InlineData("rejected", 4.00)]
    public void IsAcceptedOf_IsFalse_ForAnyOtherRefund(string status, double? amount)
    {
        Assert.False(Refund(status, (decimal?)amount).IsAcceptedOf(400, Pesos));
    }
}
