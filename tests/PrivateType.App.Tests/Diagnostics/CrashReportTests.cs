using Xunit;
using PrivateType.App.Diagnostics;

namespace PrivateType.App.Tests.Diagnostics;

public sealed class CrashReportTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), $"private-type-crash-tests-{Guid.NewGuid():N}");

    [Fact]
    public void A_crash_leaves_what_failed_and_where()
    {
        CrashReport.Write(directory, Thrown(new InvalidOperationException("message", Thrown(new FileNotFoundException("inner")))));

        var report = File.ReadAllText(Path.Combine(directory, CrashReport.FileName));
        Assert.Contains("System.InvalidOperationException (0x80131509)", report);
        Assert.Contains("System.IO.FileNotFoundException (0x80070002)", report);
        Assert.Contains($"{typeof(CrashReportTests).FullName!}.{nameof(Thrown)}", report);
        Assert.Contains(ApplicationVersion.Current!.ToString(), report);
    }

    // An error's message can quote dictated text, a file name or a microphone's name.
    [Fact]
    public void A_crash_report_never_holds_an_error_message()
    {
        CrashReport.Write(directory, Thrown(new InvalidOperationException("dictated words", Thrown(new IOException("C:\\Users\\someone")))));

        var report = File.ReadAllText(Path.Combine(directory, CrashReport.FileName));
        Assert.DoesNotContain("dictated words", report);
        Assert.DoesNotContain("someone", report);
    }

    [Fact]
    public void Only_the_last_crash_is_kept()
    {
        CrashReport.Write(directory, Thrown(new InvalidOperationException()));
        CrashReport.Write(directory, Thrown(new TimeoutException()));

        var report = File.ReadAllText(Assert.Single(Directory.GetFiles(directory)));
        Assert.Contains("System.TimeoutException", report);
        Assert.DoesNotContain("InvalidOperationException", report);
    }

    // A folder that can't be written must not hide the crash itself from Windows.
    [Fact]
    public void A_report_that_cannot_be_written_is_given_up_quietly()
    {
        Directory.CreateDirectory(directory);
        var file = Path.Combine(directory, "a file, not a folder");
        File.WriteAllText(file, string.Empty);

        Assert.Null(Record.Exception(() => CrashReport.Write(file, new InvalidOperationException())));
    }

    private static Exception Thrown(Exception exception)
    {
        try
        {
            throw exception;
        }
        catch (Exception caught)
        {
            return caught;
        }
    }

    public void Dispose()
    {
        if (Directory.Exists(directory))
            Directory.Delete(directory, recursive: true);
    }
}
