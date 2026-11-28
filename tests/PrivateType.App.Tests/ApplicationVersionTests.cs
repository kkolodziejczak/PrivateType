using Xunit;
using PrivateType.App.Settings;

namespace PrivateType.App.Tests;

public sealed class ApplicationVersionTests
{
    [Fact]
    public void Shows_the_embedded_version_on_settings_and_the_tray_menu()
    {
        var version = new Version(1, 0, 4, 0);

        Assert.Equal("1.0.4", SettingsWindow.HeaderText(version));
        Assert.Equal("PrivateType 1.0.4", DictationApplication.TrayVersionText(version));
    }
}
