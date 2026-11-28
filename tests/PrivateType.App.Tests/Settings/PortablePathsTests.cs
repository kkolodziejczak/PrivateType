using Xunit;
using PrivateType.App.Settings;

namespace PrivateType.App.Tests.Settings;

public sealed class PortablePathsTests
{
    // Only a release copy may register itself to start with Windows, so the layout decides it.
    [Theory]
    [InlineData("app", true, true)]
    [InlineData("APP", true, true)]
    [InlineData("app", false, false)]
    [InlineData("net10.0-windows", true, false)]
    public void Recognizes_a_release_copy_by_its_app_folder_under_the_launcher(string folder, bool launcherAbove, bool expected)
    {
        var release = Directory.CreateTempSubdirectory("privatetype-layout-").FullName;
        try
        {
            var baseDirectory = Directory.CreateDirectory(Path.Combine(release, folder)).FullName;
            if (launcherAbove)
                File.WriteAllBytes(Path.Combine(release, "PrivateType.exe"), []);

            Assert.Equal(expected, PortablePaths.IsReleaseLayout(baseDirectory));
            // AppContext.BaseDirectory ends with a separator.
            Assert.Equal(expected, PortablePaths.IsReleaseLayout(baseDirectory + Path.DirectorySeparatorChar));
        }
        finally
        {
            Directory.Delete(release, recursive: true);
        }
    }

    [Fact]
    public void Treats_this_build_from_a_checkout_as_not_a_release_copy()
    {
        Assert.False(PortablePaths.IsReleaseCopy);
    }
}
