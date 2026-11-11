using System.Text.RegularExpressions;
using Innovayse.Hostpanel.Plugins.MercadoPago.Domain;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Tests.Domain;

/// <summary>The idempotency keys of refunds: stable for a retry, new for another refund.</summary>
public sealed partial class MercadoPagoRequestIdsTests
{
    /// <summary>
    /// The key of refund <c>refund-1</c> of payment <c>1234567890</c> for 400 minor units, pinned so the format cannot
    /// change unnoticed.
    /// </summary>
    private const string PinnedKey = "r9H1HSvmr_OEY0Yvwssah4N4XL5c9bIBDU1UpxkUIsw";

    /// <summary>A URL-safe base64 key of 43 characters.</summary>
    /// <returns>The pattern.</returns>
    [GeneratedRegex("^[A-Za-z0-9_-]{43}$", RegexOptions.CultureInvariant)]
    private static partial Regex KeyPattern();

    /// <summary>
    /// The same refund id, payment and amount always give the same key, which is what makes a retry safe.
    /// </summary>
    [Fact]
    public void ForRefund_WithARefundId_IsStable()
    {
        var first = MercadoPagoRequestIds.ForRefund("1234567890", "refund-1", 400);
        var second = MercadoPagoRequestIds.ForRefund("1234567890", "refund-1", 400);

        Assert.Equal(first, second);
        Assert.Equal(PinnedKey, first);
        Assert.Matches(KeyPattern(), first);
    }

    /// <summary>
    /// Another refund id, another payment or another amount is another key, so a key is never reused for other content.
    /// </summary>
    [Fact]
    public void ForRefund_WithARefundId_ChangesWithAnyPart()
    {
        var keys = new[]
        {
            MercadoPagoRequestIds.ForRefund("1234567890", "refund-1", 400),
            MercadoPagoRequestIds.ForRefund("1234567890", "refund-2", 400),
            MercadoPagoRequestIds.ForRefund("1234567891", "refund-1", 400),
            MercadoPagoRequestIds.ForRefund("1234567890", "refund-1", 401),
        };

        Assert.Equal(keys.Length, keys.Distinct().Count());
    }

    /// <summary>Two refund ids that share a long beginning stay two keys: the digest is never cut.</summary>
    [Fact]
    public void ForRefund_DoesNotCutTheRefundId()
    {
        var prefix = new string('a', 64);

        Assert.NotEqual(
            MercadoPagoRequestIds.ForRefund("1", prefix + "1", 1),
            MercadoPagoRequestIds.ForRefund("1", prefix + "2", 1));
    }

    /// <summary>A blank refund id would protect nothing and is refused.</summary>
    /// <param name="refundId">The refund id.</param>
    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void ForRefund_RefusesABlankRefundId(string refundId)
    {
        Assert.Throws<ArgumentException>(() => MercadoPagoRequestIds.ForRefund("1234567890", refundId, 400));
    }

    /// <summary>
    /// A refund with no refund id gets a new key every time, because two refunds of one amount are both legitimate.
    /// </summary>
    [Fact]
    public void ForRefund_WithoutARefundId_IsNewEachTime()
    {
        var first = MercadoPagoRequestIds.ForRefund();
        var second = MercadoPagoRequestIds.ForRefund();

        Assert.NotEqual(first, second);
        Assert.Matches(KeyPattern(), first);
    }
}
