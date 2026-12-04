using Xunit;

namespace PrivateType.App.Tests;

public sealed class ApplicationVersionTests
{
    // Three parts at least, as release tags and ZIP names write it: 2.0.0, never 2.0.
    [Theory]
    [InlineData(1, 0, 4, 0, "1.0.4")]
    [InlineData(2, 0, 0, 0, "2.0.0")]
    [InlineData(1, 2, 3, 4, "1.2.3.4")]
    public void Names_a_version_by_three_parts_and_a_fourth_only_when_it_is_set(int major, int minor, int build, int revision, string number)
    {
        var version = new Version(major, minor, build, revision);

        Assert.Equal(number, ApplicationVersion.Number(version));
        Assert.Equal($"PrivateType {number}", ApplicationVersion.Label(version));
    }

    [Fact]
    public void Names_a_two_part_version_as_it_is() =>
        Assert.Equal("2.0", ApplicationVersion.Number(new Version(2, 0)));

    [Fact]
    public void The_tray_menu_names_the_version_of_the_running_copy()
    {
        var version = typeof(DictationApplication).Assembly.GetName().Version!;
        var number = version.Revision > 0 ? version.ToString(4) : version.ToString(3);

        Assert.Equal($"PrivateType {number}", DictationApplication.TrayVersionText);
    }
}
