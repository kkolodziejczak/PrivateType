namespace PrivateType.Core.Settings;

// The settings PrivateType works with, and their one way to the file. Another program can hold the file for a moment;
// a change is then used at once and written as soon as the file is free. Used on one thread, which the waits return to.
public sealed class SettingsInUse(PortableSettingsStore store, Func<TimeSpan, Task>? wait = null)
{
    private static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(500);
    private const int RetryAttempts = 40;
    private static readonly TimeSpan ClosingRetryDelay = TimeSpan.FromMilliseconds(100);
    private const int ClosingAttempts = 10;

    private readonly Func<TimeSpan, Task> wait = wait ?? Task.Delay;
    private bool unsaved;
    private bool retrying;

    public PortableSettings Current { get; private set; } = PortableSettings.Default;

    // The file stayed held for all the retries. The settings stay in use; the next save, or closing, tries again.
    public event Action<Exception>? NotSaved;

    // For this run only, such as a microphone id read in an old form.
    public void Use(PortableSettings settings) => Current = settings;

    // Throws only for settings that can never be saved, and then changes nothing.
    public void Save(PortableSettings settings)
    {
        try
        {
            SaveNow(settings);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Current = settings;
            unsaved = true;
            if (!retrying)
                _ = RetryAsync();
        }
    }

    // Saves at once or throws and changes nothing, for a window that shows the failure itself.
    public void SaveNow(PortableSettings settings)
    {
        store.Save(settings);
        Current = settings;
        unsaved = false;
    }

    // The last chance. Nobody can be told any more, so it waits up to a second for the file, then throws.
    public void SaveBeforeClosing()
    {
        for (var attempt = 1; attempt < ClosingAttempts && TrySaveUnsaved() is not null; attempt++)
            Thread.Sleep(ClosingRetryDelay);
        SaveUnsaved();
    }

    private void SaveUnsaved()
    {
        if (unsaved)
            SaveNow(Current);
    }

    private async Task RetryAsync()
    {
        retrying = true;
        Exception? failure = null;
        for (var attempt = 0; attempt < RetryAttempts && unsaved; attempt++)
        {
            await wait(RetryDelay);
            failure = TrySaveUnsaved();
        }
        retrying = false;
        if (failure is not null)
            NotSaved?.Invoke(failure);
    }

    private Exception? TrySaveUnsaved()
    {
        try
        {
            SaveUnsaved();
            return null;
        }
        catch (Exception exception)
        {
            return exception;
        }
    }
}
