using Xunit;
using PrivateType.App.Speech;

namespace PrivateType.App.Tests.Speech;

public sealed class ModelSetupWindowTests
{
    [Fact]
    public void Opens_model_terms_with_https_in_the_default_browser()
    {
        var startInfo = ModelSetupWindow.ModelTermsBrowserStartInfo();

        Assert.Equal("https://creativecommons.org/licenses/by/4.0/", startInfo.FileName);
        Assert.True(startInfo.UseShellExecute);
    }
}
