using Xunit;
using PrivateType.App.Speech;

namespace PrivateType.App.Tests.Speech;

public sealed class GraphicsAdaptersTests
{
    // The real list depends on this computer's hardware, so only what holds on every machine is checked.
    [Fact]
    public void Lists_each_named_adapter_once_without_padding()
    {
        var adapters = GraphicsAdapters.List();

        Assert.All(adapters, adapter => Assert.False(string.IsNullOrWhiteSpace(adapter.Name)));
        Assert.All(adapters, adapter => Assert.Equal(adapter.Name.Trim(), adapter.Name));
        Assert.Equal(adapters.Count, adapters.Select(adapter => adapter.Name).Distinct().Count());
    }
}
