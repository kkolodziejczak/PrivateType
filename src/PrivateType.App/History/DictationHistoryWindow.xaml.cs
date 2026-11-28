using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Interop;
using System.Windows.Threading;
using PrivateType.App.Hotkeys;
using PrivateType.App.Interop;
using PrivateType.App.Styles;
using PrivateType.Core.Dictation;
using PrivateType.Core.Settings;
using Forms = System.Windows.Forms;
using Input = System.Windows.Input;

namespace PrivateType.App.History;

// A Win+V style list of recent dictations. Choosing one closes the window and reports it through
// Chosen; the caller pastes it into the window that was active before this one opened.
public partial class DictationHistoryWindow : Window
{
    private readonly DictationHistory history;
    private readonly TimeProvider clock;
    private readonly Func<nint> foregroundWindow;
    private readonly HistoryDismissal dismissal;
    // Activation events miss a switch between two other apps while the list never held the foreground.
    private readonly DispatcherTimer foregroundWatch = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private bool closing;

    internal DictationHistoryWindow(DictationHistory history, TimeProvider clock, Func<nint>? foregroundWindow = null, PortableSettings? settings = null)
    {
        InitializeComponent();
        this.history = history;
        this.clock = clock;
        ShowFirstShortcut(settings);
        this.foregroundWindow = foregroundWindow ?? NativeMethods.GetForegroundWindow;
        dismissal = new HistoryDismissal(this.foregroundWindow());
        Refresh(selectIndex: 0);
        Loaded += (_, _) =>
        {
            CenterOnPointerScreen();
            FocusSelection();
            foregroundWatch.Start();
        };
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(CenterOnPointerScreen);
        // Judged once the activation change has settled, never mid-handover.
        Activated += (_, _) => Dispatcher.BeginInvoke(CloseIfUserMovedOn, DispatcherPriority.Input);
        Deactivated += (_, _) => Dispatcher.BeginInvoke(CloseIfUserMovedOn, DispatcherPriority.Input);
        foregroundWatch.Tick += (_, _) => CloseIfUserMovedOn();
        Closing += (_, _) =>
        {
            closing = true;
            CloseReason ??= "closed";
        };
        // A dictation can finish, or an entry expire, while the list is open.
        history.Changed += RefreshAfterChange;
        Closed += (_, _) =>
        {
            foregroundWatch.Stop();
            history.Changed -= RefreshAfterChange;
        };
    }

    // Why the list closed: chosen, escape, button, focus-lost, or closed (by the app).
    internal string? CloseReason { get; private set; }

    internal bool HeldForeground => dismissal.HeldForeground;

    private void CloseIfUserMovedOn()
    {
        var handle = new WindowInteropHelper(this).Handle;
        if (closing || handle == nint.Zero)
            return;

        if (dismissal.ShouldClose(foregroundWindow(), handle))
            CloseOnce("focus-lost");
    }

    private void RefreshAfterChange()
    {
        var selected = (EntriesList.SelectedItem as DictationHistoryItem)?.Entry.Id;
        var entries = history.Snapshot();
        var index = entries.ToList().FindIndex(entry => entry.Id == selected);
        Refresh(index < 0 ? 0 : index);
    }

    public event Action<DictationHistoryEntry>? Chosen;

    // The empty list's titles say what the list is for; the line under each says what to do.
    internal const string OffText = "Recent dictations are off";
    internal const string OffStep = "Turn them on in Settings → Recent dictations.";
    internal const string EmptyListText = "No dictations to paste yet";

    // The list's privacy note: always in memory, and when the Keep dictations setting deletes entries.
    internal static string RetentionText(string retention) => "Kept in memory · " + retention switch
    {
        DictationHistoryRetentions.OneHour => "deleted after 1 hour",
        DictationHistoryRetentions.FifteenMinutes => "deleted after 15 minutes",
        _ => "cleared when PrivateType exits"
    };

    // The empty list names the dictation shortcut as the keys to press.
    private string shortcutVerb = "Hold your dictation shortcut";
    private string shortcutRest = "and speak in any app.";
    private string? shortcutLabel;

    private void ShowFirstShortcut(PortableSettings? settings)
    {
        var label = shortcutLabel = settings is null ? null : DictationHotkey.Dictation(settings.DictationKey).Label;
        var toggle = settings?.ShortcutMode == DictationShortcutModes.Toggle;
        shortcutVerb = (toggle ? "Press" : "Hold") + (label is null ? " your dictation shortcut" : string.Empty);
        shortcutRest = toggle ? "and speak, then press it again." : "and speak in any app.";
        EmptyShortcutKeys.ItemsSource = KeycapLegendsConverter.Split(label);
    }

    internal int VisibleCount => EntriesList.Items.Count;

    internal string? EmptyMessage => EmptyPanel.Visibility == Visibility.Visible ? EmptyTitle.Text : null;

    // Off: the title says so and the line says where to turn it on. Empty: how to make the first dictation.
    private void ShowEmptyMessage()
    {
        var message = history.IsEnabled ? FirstDictationMessage() : OffMessage;
        EmptyTitle.Text = message.Title;
        EmptyVerb.Text = message.Verb;
        EmptyShortcutKeys.Visibility = message.ShowsKeys ? Visibility.Visible : Visibility.Collapsed;
        EmptyRest.Text = message.Rest;
        AutomationProperties.SetName(EmptyPanel, $"{message.Title}. {message.Verb}{message.SpokenKeys} {message.Rest}");
    }

    // SpokenKeys is what a screen reader reads for the shown keys: empty while the shortcut is unknown.
    private readonly record struct EmptyListMessage(string Title, string Verb, bool ShowsKeys, string SpokenKeys, string Rest);

    private static readonly EmptyListMessage OffMessage = new(OffText, string.Empty, ShowsKeys: false, string.Empty, OffStep);

    private EmptyListMessage FirstDictationMessage() =>
        new(EmptyListText, shortcutVerb, ShowsKeys: true, shortcutLabel is null ? string.Empty : $" {shortcutLabel}", shortcutRest);

    internal void Refresh(int selectIndex)
    {
        var now = clock.GetUtcNow();
        var items = history.Snapshot().Select(entry => DictationHistoryItem.From(entry, now, TimeZoneInfo.Local)).ToArray();
        EntriesList.ItemsSource = items;
        EntriesList.Visibility = items.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        EmptyPanel.Visibility = items.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        KeyHintText.Visibility = EntriesList.Visibility;
        RetentionNote.Text = RetentionText(history.Retention);
        ShowEmptyMessage();
        ClearAllButton.IsEnabled = items.Length > 0;
        if (items.Length > 0)
            EntriesList.SelectedIndex = Math.Clamp(selectIndex, 0, items.Length - 1);
    }

    private void HandleKeys(object sender, Input.KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Input.Key.Escape:
                CloseOnce("escape");
                e.Handled = true;
                break;
            case Input.Key.Enter when EntriesList.SelectedItem is DictationHistoryItem item:
                Choose(item);
                e.Handled = true;
                break;
            case Input.Key.Delete when EntriesList.SelectedItem is DictationHistoryItem item:
                Remove(item);
                e.Handled = true;
                break;
        }
    }

    private void ChooseClickedEntry(object sender, Input.MouseButtonEventArgs e)
    {
        if (IsInsideButton(e.OriginalSource as DependencyObject))
            return;

        if (((FrameworkElement)sender).DataContext is DictationHistoryItem item)
            Choose(item);
    }

    private void RemoveEntry(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).Tag is DictationHistoryItem item)
            Remove(item);
    }

    private void Remove(DictationHistoryItem item)
    {
        var index = EntriesList.Items.IndexOf(item);
        history.Remove(item.Entry.Id);
        Refresh(index);
        FocusSelection();
    }

    private void ClearAll(object sender, RoutedEventArgs e)
    {
        history.Clear();
        Refresh(selectIndex: 0);
    }

    private void Choose(DictationHistoryItem item)
    {
        CloseOnce("chosen");
        Chosen?.Invoke(item.Entry);
    }

    private void CloseWindow(object sender, RoutedEventArgs e) => CloseOnce("button");

    private void CloseOnce(string reason)
    {
        if (closing)
            return;

        closing = true;
        CloseReason = reason;
        Close();
    }

    private void FocusSelection()
    {
        if (EntriesList.SelectedIndex < 0)
        {
            Focus();
            return;
        }

        EntriesList.UpdateLayout();
        EntriesList.ScrollIntoView(EntriesList.SelectedItem);
        if (EntriesList.ItemContainerGenerator.ContainerFromIndex(EntriesList.SelectedIndex) is UIElement container)
            container.Focus();
    }

    // Opened from a global shortcut, so another app owns the foreground and Windows refuses a plain
    // Activate. Sharing that app's input queue for the call lets the list take keyboard focus.
    // Windows can still refuse; the list then stays on top until clicked. Returns whether it holds
    // the foreground now.
    internal bool TakeForeground()
    {
        var handle = new WindowInteropHelper(this).Handle;
        if (handle == nint.Zero)
            return false;

        var foregroundThread = NativeMethods.GetWindowThreadProcessId(NativeMethods.GetForegroundWindow(), out _);
        var currentThread = NativeMethods.GetCurrentThreadId();
        var attached = foregroundThread != 0 && foregroundThread != currentThread && NativeMethods.AttachThreadInput(currentThread, foregroundThread, true);
        try
        {
            NativeMethods.BringWindowToTop(handle);
            NativeMethods.SetForegroundWindow(handle);
            Activate();
        }
        finally
        {
            if (attached)
                NativeMethods.AttachThreadInput(currentThread, foregroundThread, false);
        }
        FocusSelection();
        return foregroundWindow() == handle;
    }

    // Centered horizontally, a third of the way down the work area of the monitor under the pointer.
    // Positioned in physical pixels so mixed-DPI monitors cannot misplace it.
    private void CenterOnPointerScreen()
    {
        var handle = new WindowInteropHelper(this).Handle;
        if (handle == nint.Zero || !NativeMethods.GetCursorPos(out var pointer) || !NativeMethods.GetWindowRect(handle, out var bounds))
            return;

        var workArea = Forms.Screen.FromPoint(new System.Drawing.Point(pointer.X, pointer.Y)).WorkingArea;
        var width = bounds.Right - bounds.Left;
        var height = bounds.Bottom - bounds.Top;
        var x = workArea.Left + Math.Max(0, (workArea.Width - width) / 2);
        var y = workArea.Top + Math.Max(0, Math.Min((workArea.Height - height) / 3, workArea.Height - height));
        NativeMethods.SetWindowPos(handle, nint.Zero, x, y, 0, 0, NativeMethods.SwpNoSize | NativeMethods.SwpNoZOrder | NativeMethods.SwpNoActivate);
    }

    private static bool IsInsideButton(DependencyObject? element)
    {
        for (var current = element; current is not null; current = System.Windows.Media.VisualTreeHelper.GetParent(current))
        {
            if (current is System.Windows.Controls.Primitives.ButtonBase)
                return true;
            if (current is System.Windows.Controls.ListBoxItem)
                return false;
        }

        return false;
    }
}

public sealed record DictationHistoryItem(DictationHistoryEntry Entry, string Preview, string Details, bool ShowNotInserted)
{
    internal static DictationHistoryItem From(DictationHistoryEntry entry, DateTimeOffset now, TimeZoneInfo timeZone)
    {
        var preview = string.Join(' ', entry.Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return new DictationHistoryItem(entry, preview, Age(entry.FinishedAt, now, timeZone), !entry.Inserted);
    }

    internal static string Age(DateTimeOffset finishedAt, DateTimeOffset now, TimeZoneInfo timeZone)
    {
        var age = now - finishedAt;
        if (age < TimeSpan.FromMinutes(1))
            return "Just now";
        if (age < TimeSpan.FromHours(1))
            return $"{(int)age.TotalMinutes} min ago";

        var local = TimeZoneInfo.ConvertTime(finishedAt, timeZone);
        var today = TimeZoneInfo.ConvertTime(now, timeZone).Date;
        return local.Date == today
            ? local.ToString("HH:mm", CultureInfo.InvariantCulture)
            : local.ToString("d MMM, HH:mm", CultureInfo.InvariantCulture);
    }
}
