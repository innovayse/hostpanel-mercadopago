using Hostpanel.Sdk.Plugins.Store;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Tests.Support;

/// <summary>
/// A stand-in for the plugin store of the host, which the call object requires. The webhook never uses it, so every
/// member refuses.
/// </summary>
internal sealed class FakePluginStore : IPluginStore
{
    /// <inheritdoc/>
    public Task<string?> GetAsync(string key, CancellationToken ct)
    {
        throw new NotSupportedException();
    }

    /// <inheritdoc/>
    public Task SetAsync(string key, string value, CancellationToken ct)
    {
        throw new NotSupportedException();
    }

    /// <inheritdoc/>
    public Task<bool> RemoveAsync(string key, CancellationToken ct)
    {
        throw new NotSupportedException();
    }
}
