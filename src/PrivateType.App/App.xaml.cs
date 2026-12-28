using System.Windows;
using PrivateType.App.Copies;
using PrivateType.App.Diagnostics;
using PrivateType.App.Settings;

namespace PrivateType.App;

public partial class App : System.Windows.Application
{
    private DictationApplication? application;

    protected override void OnStartup(StartupEventArgs e)
    {
        CrashReport.WatchFor(PortablePaths.SettingsDirectory);
        WindowsTaskbarIdentity.Apply();
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        application = new DictationApplication();
        application.Start();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        application?.Dispose();
        base.OnExit(e);
    }
}
