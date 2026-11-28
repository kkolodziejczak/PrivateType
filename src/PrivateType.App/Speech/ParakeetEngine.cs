using System.Diagnostics;
using System.IO;
using ParakeetRuntime.Net;
using PrivateType.Core.Settings;

namespace PrivateType.App.Speech;

// Runs Parakeet TDT inside this process on the ParakeetRuntime package. It loads the file
// PrivateType downloaded and verified, which is the package's own pinned file.
// The engine transcribes one request at a time and queues the rest.
// load takes the model file, the engine options and the load deadline; it is the package's own loader unless a test
// stands in for it.
internal sealed class ParakeetEngine(
    Action<string, Exception?, (string Name, object? Value)[]?> diagnostics,
    Func<string, SpeechEngineOptions, TimeSpan, Task<SpeechEngine>>? load = null) : IDisposable
{
    private readonly Func<string, SpeechEngineOptions, TimeSpan, Task<SpeechEngine>> load =
        load ?? ((modelPath, options, loadDeadline) => LoadFromFileAsync(modelPath, options, loadDeadline, diagnostics));
    private SpeechEngine? engine;

    public bool IsReady => engine is not null;

    public string? Backend => engine?.Backend;

    public bool IsUsingGpu => engine?.IsUsingGpu ?? false;

    public string? LoadedDevicePreference { get; private set; }

    internal const string MissingModelMessage = "The verified speech model file is missing. Restart PrivateType to download it again.";

    public async Task StartAsync(string modelPath, string devicePreference, TimeSpan loadDeadline)
    {
        Stop();
        var started = Stopwatch.GetTimestamp();
        try
        {
            // Startup checked the file; it can still be deleted while PrivateType runs.
            if (!File.Exists(modelPath))
                throw new FileNotFoundException(MissingModelMessage, modelPath);
            var loaded = await load(modelPath, Options(devicePreference), loadDeadline);
            engine = loaded;
            LoadedDevicePreference = devicePreference;
            diagnostics("runtime.loaded", null,
            [
                ("backend", loaded.Backend),
                ("usingGpu", loaded.IsUsingGpu),
                ("tookSeconds", Seconds(started))
            ]);
        }
        catch (Exception exception)
        {
            diagnostics("runtime.load.failed", exception, [("error", exception.GetType().Name), ("tookSeconds", Seconds(started))]);
            throw;
        }
    }

    // Automatic lets the engine choose a graphics card and skip integrated graphics; naming an adapter
    // uses it even when it is integrated. Either falls back to the processor when the adapter can't run it.
    private static SpeechEngineOptions Options(string devicePreference) =>
        devicePreference == ModelDevices.Processor ? new SpeechEngineOptions(UseGpu: false)
        : ModelDevices.AdapterName(devicePreference) is { } adapter ? new SpeechEngineOptions(GpuNameContains: adapter)
        : new SpeechEngineOptions();

    private static async Task<SpeechEngine> LoadFromFileAsync(
        string modelPath, SpeechEngineOptions options, TimeSpan loadDeadline, Action<string, Exception?, (string Name, object? Value)[]?> record)
    {
        var started = Stopwatch.GetTimestamp();
        var model = new SpeechModel(Path.GetDirectoryName(modelPath)!, SpeechModel.Parakeet);
        // The package keeps a small record beside the file once it has checked it, so only the first load
        // reads the whole file. The check happens in place; nothing is copied or downloaded. It reads at the
        // disk's speed, which on a slow portable drive can take longer than a load, so the deadline starts after it.
        if (!model.IsInstalled)
        {
            await model.InstallFromFileAsync(modelPath, null, CancellationToken.None);
            record("runtime.model.checked", null, [("tookSeconds", Seconds(started))]);
        }

        using var deadline = new CancellationTokenSource(loadDeadline);
        return await SpeechEngine.LoadAsync(model, options, deadline.Token);
    }

    public async Task<string> TranscribeAsync(float[] samples16KhzMono, CancellationToken cancellationToken)
    {
        var running = engine ?? throw new InvalidOperationException("The speech engine is not loaded.");
        var started = Stopwatch.GetTimestamp();
        var text = await running.TranscribeAsync(samples16KhzMono, cancellationToken);
        diagnostics("runtime.transcribed", null,
        [
            ("audioSeconds", Math.Round(samples16KhzMono.Length / 16000.0, 1)),
            ("tookSeconds", Seconds(started)),
            ("backend", running.Backend)
        ]);
        return text;
    }

    // Waits for a running transcription to finish before the model is released.
    public void Stop()
    {
        var running = engine;
        engine = null;
        LoadedDevicePreference = null;
        if (running is null)
            return;
        var started = Stopwatch.GetTimestamp();
        running.Dispose();
        diagnostics("runtime.unloaded", null, [("tookSeconds", Seconds(started))]);
    }

    public void Dispose() => Stop();

    private static double Seconds(long started) => Math.Round(Stopwatch.GetElapsedTime(started).TotalSeconds, 2);
}
