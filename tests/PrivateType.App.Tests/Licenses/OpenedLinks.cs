using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using Xunit;
using PrivateType.App.Interop;

namespace PrivateType.App.Tests.Licenses;

// Tests that click a link replace ShellLauncher for the whole process, so they never run at the same time.
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class OpenedLinksCollection
{
    public const string Name = "Opened links";
}

// Builds and clicks the app's windows on one UI thread with the app's theme, as App does, and records what
// ShellLauncher was asked to open instead of opening it.
internal static class OpenedLinks
{
    private static readonly Lazy<Dispatcher> ui = new(StartUiThread);

    public static IReadOnlyList<ProcessStartInfo> While(Action click)
    {
        var opened = new List<ProcessStartInfo>();
        var original = ShellLauncher.Start;
        ShellLauncher.Start = startInfo =>
        {
            opened.Add(startInfo);
            return null;
        };
        try
        {
            ui.Value.Invoke(click);
            // An automation peer's click is queued; let it run.
            ui.Value.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        }
        finally
        {
            ShellLauncher.Start = original;
        }
        return opened;
    }

    private static Dispatcher StartUiThread()
    {
        var started = new TaskCompletionSource<Dispatcher>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                // Only the theme: instantiating App would start a real PrivateType.
                var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                application.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/PrivateType;component/Styles/Theme.xaml", UriKind.Relative) });
                started.SetResult(Dispatcher.CurrentDispatcher);
            }
            catch (Exception exception)
            {
                started.SetException(exception);
                return;
            }
            Dispatcher.Run();
        }) { IsBackground = true, Name = "Test UI thread" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return started.Task.GetAwaiter().GetResult();
    }
}
