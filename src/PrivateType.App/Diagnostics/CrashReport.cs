using System.Diagnostics;
using System.IO;
using System.Text;

namespace PrivateType.App.Diagnostics;

// An error nothing handled closes PrivateType, and its diagnostics, kept only in memory, go with it. This leaves one
// small file about the last such error: what failed and where in the code. An error's message is left out, because it can
// quote dictated text, a path or a device name.
internal static class CrashReport
{
    internal const string FileName = "last-crash.txt";

    // Also sees an error on the window thread, which WPF rethrows when nothing handled it.
    public static void WatchFor(string directory) => AppDomain.CurrentDomain.UnhandledException += (_, e) =>
    {
        if (e.ExceptionObject is Exception exception)
            Write(directory, exception);
    };

    internal static void Write(string directory, Exception exception)
    {
        try
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, FileName), Describe(exception));
        }
        catch (Exception)
        {
            // PrivateType is closing because of the first error; Windows still records that one.
        }
    }

    private static string Describe(Exception exception)
    {
        var report = new StringBuilder()
            .AppendLine($"PrivateType {ApplicationVersion.Current}, Windows {Environment.OSVersion.Version}, .NET {Environment.Version}")
            .AppendLine($"{DateTimeOffset.UtcNow:yyyy-MM-dd HH:mm:ss} UTC");
        for (var error = exception; error is not null; error = error.InnerException)
        {
            report.AppendLine().AppendLine($"{error.GetType().FullName} (0x{error.HResult:X8})");
            foreach (var frame in new StackTrace(error, fNeedFileInfo: false).GetFrames())
                report.AppendLine($"  at {Place(frame)}");
        }
        return report.ToString();
    }

    private static string Place(StackFrame frame) =>
        frame.GetMethod() is { } method ? $"{method.DeclaringType?.FullName}.{method.Name}" : "unknown code";
}
