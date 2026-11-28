using Xunit;

namespace PrivateType.App.Tests;

public sealed class ApplicationVersionTests
{
    [Theory]
    [InlineData(1, 0, 4, 0, "1.0.4")]
    [InlineData(2, 0, 0, 0, "2.0")]
    [InlineData(1, 2, 3, 4, "1.2.3.4")]
    public void Names_a_version_without_its_trailing_zero_fields(int major, int minor, int build, int revision, string number)
    {
        var version = new Version(major, minor, build, revision);

        Assert.Equal(number, ApplicationVersion.Number(version));
        Assert.Equal($"PrivateType {number}", ApplicationVersion.Label(version));
    }

    [Fact]
    public void The_tray_menu_names_the_version_of_the_running_copy()
    {
        var version = typeof(DictationApplication).Assembly.GetName().Version!;
        int[] fields = [version.Major, version.Minor, version.Build, version.Revision];
        var shown = fields.Length;
        while (shown > 2 && fields[shown - 1] == 0)
            shown--;

        Assert.Equal($"PrivateType {string.Join('.', fields[..shown])}", DictationApplication.TrayVersionText);
    }
}
