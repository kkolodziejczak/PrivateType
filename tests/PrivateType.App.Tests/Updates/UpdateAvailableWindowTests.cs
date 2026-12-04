using System.Globalization;
using Xunit;
using PrivateType.App.Updates;

namespace PrivateType.App.Tests.Updates;

public sealed class UpdateAvailableWindowTests
{
    // The window is in English, so its date is too, whatever the Windows format settings say.
    [Fact]
    public void Writes_the_release_date_in_english_on_any_windows_format()
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("pl-PL");

            Assert.Equal("2 December 2026", UpdateAvailableWindow.ReleasedDate(new DateTimeOffset(2026, 12, 2, 12, 0, 0, TimeSpan.Zero)));
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }
}
