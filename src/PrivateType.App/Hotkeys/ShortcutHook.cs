using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using PrivateType.App.Interop;
using PrivateType.Core.Settings;

namespace PrivateType.App.Hotkeys;

// Windows sends every key press of every program through the hook and waits for its answer, and silently removes a hook
// that answers too late. So the hook has its own thread, which never waits for a window, a file or the clipboard. That
// thread alone touches the router and the reservation; the events are raised on it, so a listener must not block.
internal sealed class ShortcutHook : IDictationShortcut, IDisposable
{
    private const int LlkhfInjected = 0x10;
    internal const string NoAvailableShortcutMessage = "The dictation shortcut is in use by another program. Close another PrivateType copy that may be using it, or choose another shortcut in Settings.";

    private readonly NativeMethods.HookProc callback;
    private nint hook;
    private readonly ShortcutKeyRouter router = new();
    private HotkeyReservation? reservation;
    private readonly Dispatcher hookThread;
    private bool disposed;

    public ShortcutHook()
    {
        callback = HookCallback;
        hookThread = StartHookThread();
    }

    private static Dispatcher StartHookThread()
    {
        var started = new TaskCompletionSource<Dispatcher>();
        new Thread(() =>
        {
            started.SetResult(Dispatcher.CurrentDispatcher);
            Dispatcher.Run();
        })
        {
            Name = "Dictation shortcut",
            IsBackground = true,
            Priority = ThreadPriority.AboveNormal
        }.Start();
        return started.Task.Result;
    }

    // Nothing runs after closing; a late step of a dictation may still ask.
    private T? OnHookThread<T>(Func<T> action) => disposed ? default : hookThread.Invoke(action);

    private void OnHookThread(Action action)
    {
        if (!disposed)
            hookThread.Invoke(action);
    }

    // Carries the press number, read here as the key event happens, for EndToggle.
    public event Action<long>? Held;
    public event Action? Released;
    public event Action? HistoryRequested;

    public KeyChord HistoryShortcut
    {
        set => OnHookThread(() => router.HistoryShortcut = value);
    }

    public bool HistoryShortcutEnabled
    {
        set => OnHookThread(() => router.HistoryShortcutEnabled = value);
    }

    public bool ToggleMode
    {
        get => OnHookThread(() => router.ToggleMode);
        set => OnHookThread(() => router.ToggleMode = value);
    }

    // False when another program holds the shortcut: the hook still runs, and a later Resume can take another one.
    public bool Start(HotkeyDefinition hotkey) => OnHookThread(() => Install(hotkey));

    private bool Install(HotkeyDefinition hotkey)
    {
        hook = NativeMethods.SetWindowsHookExW(NativeMethods.WhKeyboardLl, callback, NativeMethods.GetModuleHandleW(Process.GetCurrentProcess().MainModule?.ModuleName), 0);
        if (hook == nint.Zero)
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not register the global dictation shortcut.");

        reservation = HotkeyReservation.TryReserve(hotkey);
        return reservation is not null;
    }

    // A dictation still held is released, as its own release can no longer reach PrivateType.
    public void Suspend() => OnHookThread(() =>
    {
        reservation?.Dispose();
        reservation = null;
        router.Suspended = true;
        ReleaseHeld();
    });

    // Ends a held or toggled-on dictation as its own release would. It is announced like a key release, so it
    // follows its press in the same queue.
    public void ReleaseHeld() => OnHookThread(() =>
    {
        if (router.Clear())
            Released?.Invoke();
    });

    public bool ReleaseIfKeyIsUp() => OnHookThread(() =>
    {
        if (!router.ReleaseIfPhysicallyUp(NativeMethods.IsKeyDown))
            return false;

        Released?.Invoke();
        return true;
    });

    // True when this press's toggled-on dictation was ended, so the next press starts a new one.
    public bool EndToggle(long press) => OnHookThread(() => router.EndToggle(press));

    // False when the shortcut is taken; dictation then stays off until a resume succeeds.
    public bool Resume(HotkeyDefinition hotkey) => OnHookThread(() =>
    {
        // Replace an active reservation rather than failing, so a repeated resume cannot leave
        // the app without a working shortcut.
        reservation?.Dispose();
        reservation = HotkeyReservation.TryReserve(hotkey);
        router.Suspended = false;
        return reservation is not null;
    });

    public void Dispose()
    {
        OnHookThread(Uninstall);
        disposed = true;
        hookThread.InvokeShutdown();
    }

    private void Uninstall()
    {
        if (hook != nint.Zero)
            NativeMethods.UnhookWindowsHookEx(hook);
        hook = nint.Zero;
        reservation?.Dispose();
        reservation = null;
        router.Clear();
    }

    private nint HookCallback(int code, nint wParam, nint lParam)
    {
        if (code < 0)
            return NativeMethods.CallNextHookEx(hook, code, wParam, lParam);
        var key = Marshal.ReadInt32(lParam);
        var injected = (Marshal.ReadInt32(lParam, 8) & LlkhfInjected) != 0;
        var route = router.Route(wParam, key, reservation?.Hotkey, NativeMethods.IsKeyDown, injected);
        if (route == KeyRoute.PassThrough)
            return NativeMethods.CallNextHookEx(hook, code, wParam, lParam);

        Act(route, key);
        return 1;
    }

    private void Act(KeyRoute route, int key)
    {
        if (route == KeyRoute.ReplayModifierRelease)
            ModifierReleaseMask.Replay((ushort)key);
        if (route == KeyRoute.StartDictation)
        {
            Held?.Invoke(router.Press);
            return;
        }
        var announce = route switch
        {
            KeyRoute.OpenHistory => HistoryRequested,
            KeyRoute.StopDictation => Released,
            _ => null
        };
        announce?.Invoke();
    }
}
