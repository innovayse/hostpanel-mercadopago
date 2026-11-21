using Innovayse.Hostpanel.Plugins.MercadoPago.Domain;
using Innovayse.Hostpanel.Plugins.MercadoPago.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Tests.Domain;

/// <summary>The check of the <c>x-signature</c> header of a notification.</summary>
public sealed class MercadoPagoWebhookSignatureTests
{
    /// <summary>A payment id used by the signed notifications.</summary>
    private const string DataId = "123456";

    /// <summary>A notification signed with the secret, with every part present, is valid.</summary>
    [Fact]
    public void IsValid_ForACorrectSignature_IsTrue()
    {
        var header = WebhookCalls.SignatureHeader(WebhookCalls.Secret, DataId, WebhookCalls.RequestId);

        Assert.True(MercadoPagoWebhookSignature.IsValid(WebhookCalls.Secret, header, WebhookCalls.RequestId, DataId));
    }

    /// <summary>
    /// A part whose value is absent is left out of the signed text, and an id of letters and digits is signed in lower
    /// case.
    /// </summary>
    /// <param name="dataId">The <c>data.id</c> of the notification.</param>
    /// <param name="requestId">The request id of the notification.</param>
    [Theory]
    [InlineData(null, WebhookCalls.RequestId)]
    [InlineData(DataId, null)]
    [InlineData(null, null)]
    [InlineData("ORD01JQ4S4KY8HWQ6NA5PXB65B3D3", WebhookCalls.RequestId)]
    public void IsValid_LeavesOutAbsentPartsAndLowerCasesTheId(string? dataId, string? requestId)
    {
        var header = WebhookCalls.SignatureHeader(WebhookCalls.Secret, dataId, requestId);

        Assert.True(MercadoPagoWebhookSignature.IsValid(WebhookCalls.Secret, header, requestId, dataId));
    }

    /// <summary>A signature made with another secret is refused.</summary>
    [Fact]
    public void IsValid_ForAWrongSecret_IsFalse()
    {
        var header = WebhookCalls.SignatureHeader("another-secret", DataId, WebhookCalls.RequestId);

        Assert.False(MercadoPagoWebhookSignature.IsValid(WebhookCalls.Secret, header, WebhookCalls.RequestId, DataId));
    }

    /// <summary>A notification whose id or request id was changed after signing is refused.</summary>
    [Fact]
    public void IsValid_ForATamperedPart_IsFalse()
    {
        var header = WebhookCalls.SignatureHeader(WebhookCalls.Secret, DataId, WebhookCalls.RequestId);

        Assert.False(MercadoPagoWebhookSignature.IsValid(WebhookCalls.Secret, header, WebhookCalls.RequestId, "654321"));
        Assert.False(MercadoPagoWebhookSignature.IsValid(WebhookCalls.Secret, header, "another-request", DataId));
        Assert.False(MercadoPagoWebhookSignature.IsValid(WebhookCalls.Secret, header, WebhookCalls.RequestId, null));
    }

    /// <summary>A missing, blank or malformed header, or a blank secret, is refused.</summary>
    /// <param name="header">The header value.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("garbage")]
    [InlineData("ts=1742505638683")]
    [InlineData("v1=abcd")]
    [InlineData("ts=,v1=abcd")]
    [InlineData("ts=1742505638683,v1=not-hex")]
    [InlineData("ts=1742505638683,v1=abcd")]
    [InlineData("ts=1,ts=2,v1=abcd")]
    public void IsValid_ForAMalformedHeader_IsFalse(string? header)
    {
        Assert.False(MercadoPagoWebhookSignature.IsValid(WebhookCalls.Secret, header, WebhookCalls.RequestId, DataId));
    }

    /// <summary>With no secret saved, nothing can be verified, so even a signature made with an empty key is refused.</summary>
    /// <param name="secret">The secret.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void IsValid_WithoutASecret_IsFalse(string? secret)
    {
        var header = WebhookCalls.SignatureHeader(string.Empty, DataId, WebhookCalls.RequestId);

        Assert.False(MercadoPagoWebhookSignature.IsValid(secret, header, WebhookCalls.RequestId, DataId));
    }
}
