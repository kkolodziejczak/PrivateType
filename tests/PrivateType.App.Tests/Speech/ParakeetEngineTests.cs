using ParakeetRuntime.Net.Models;
using ParakeetRuntime.Net.Testing;
using Xunit;
using PrivateType.Core.Model;

namespace PrivateType.App.Tests.Speech;

public sealed class ParakeetEngineTests : IDisposable
{
    private readonly string modelPath =
        Path.Combine(Directory.CreateTempSubdirectory("privatetype-engine-").FullName, ParakeetModel.Manifest.FileName);
    private readonly List<string> recorded = [];

    public ParakeetEngineTests() => File.WriteAllBytes(modelPath, []);

    public void Dispose() => Directory.Delete(Path.GetDirectoryName(modelPath)!, recursive: true);

    // The in-process engine loads the Parakeet file PrivateType downloads, and ParakeetRuntime refuses
    // any file but its own pin. A package update that pins another file must update the download too.
    [Fact]
    public void Downloads_the_exact_Parakeet_file_the_runtime_package_loads()
    {
        var downloaded = ParakeetModel.Manifest;
        var loaded = SpeechModel.Parakeet;

        Assert.Equal(loaded.Source, downloaded.DownloadUri);
        Assert.Equal(loaded.FileName, downloaded.FileName);
        Assert.Equal(loaded.Bytes, downloaded.ExpectedBytes);
        Assert.Equal(loaded.Sha256, downloaded.Sha256, ignoreCase: true);
    }

    // The device choice is stored in settings as "processor", "automatic" or "gpu:" and the adapter's name.
    // Naming the adapter makes the engine use only that one, even when it is integrated graphics.
    [Theory]
    [InlineData("processor", "Intel(R) Arc(TM) Graphics", false)]
    [InlineData("gpu:Intel(R) Arc(TM) Graphics", "Intel(R) Arc(TM) Graphics", true)]
    [InlineData("gpu:Intel(R) Arc(TM) Graphics", "NVIDIA GeForce MX450", false)]
    [InlineData("automatic", "NVIDIA GeForce MX450", true)]
    public async Task Runs_on_the_chosen_device(string devicePreference, string graphicsCard, bool onGpu)
    {
        using var engine = Engine(new FakeSpeechModel { HasGpu = true, GpuName = graphicsCard });

        await engine.StartAsync(modelPath, devicePreference, TimeSpan.FromSeconds(5));

        Assert.True(engine.IsReady);
        Assert.Equal(onGpu, engine.IsUsingGpu);
        Assert.Equal(devicePreference, engine.LoadedDevicePreference);
    }

    // The package checks the downloaded file in place the first time, then trusts its own record of that check.
    [Fact]
    public async Task Checks_the_downloaded_file_only_until_the_package_has_it()
    {
        string? folder = null;
        var model = new FakeSpeechModel { IsInstalled = false };
        using var engine = new PrivateType.App.Speech.ParakeetEngine(Record, modelFolder =>
        {
            folder = modelFolder;
            return model;
        });

        await engine.StartAsync(modelPath, "automatic", TimeSpan.FromSeconds(5));
        await engine.StartAsync(modelPath, "automatic", TimeSpan.FromSeconds(5));

        Assert.Equal(Path.GetDirectoryName(modelPath), folder);
        Assert.True(model.IsInstalled);
        Assert.Single(recorded, "runtime.model.checked");
        Assert.Equal(2, model.LoadedEngines.Count);
    }

    [Fact]
    public async Task Transcribes_with_the_loaded_model()
    {
        var model = new FakeSpeechModel { Otherwise = "Hello there." };
        using var engine = Engine(model);
        await engine.StartAsync(modelPath, "processor", TimeSpan.FromSeconds(5));

        var text = await engine.TranscribeAsync(new float[16000], CancellationToken.None);

        Assert.Equal("Hello there.", text);
        Assert.Equal(16000, Assert.Single(model.LoadedEngines[0].Requests).Samples16KhzMono.Length);
        Assert.Contains("runtime.transcribed", recorded);
    }

    [Fact]
    public async Task Stopping_releases_the_model()
    {
        var model = new FakeSpeechModel();
        using var engine = Engine(model);
        await engine.StartAsync(modelPath, "processor", TimeSpan.FromSeconds(5));

        engine.Stop();

        Assert.False(engine.IsReady);
        Assert.Null(engine.LoadedDevicePreference);
        Assert.True(model.LoadedEngines[0].IsDisposed);
        await Assert.ThrowsAsync<InvalidOperationException>(() => engine.TranscribeAsync(new float[16000], CancellationToken.None));
    }

    [Fact]
    public async Task A_failed_load_leaves_no_model_and_says_why()
    {
        using var engine = Engine(new FakeSpeechModel { LoadFailure = new OutOfMemoryException() });

        await Assert.ThrowsAsync<OutOfMemoryException>(() => engine.StartAsync(modelPath, "automatic", TimeSpan.FromSeconds(5)));

        Assert.False(engine.IsReady);
        Assert.Contains("runtime.load.failed", recorded);
    }

    // Startup checked the file, but it can still be deleted while PrivateType runs.
    [Fact]
    public async Task A_deleted_model_file_is_never_handed_to_the_package()
    {
        var model = new FakeSpeechModel();
        using var engine = Engine(model);
        File.Delete(modelPath);

        var missing = await Assert.ThrowsAsync<FileNotFoundException>(() => engine.StartAsync(modelPath, "automatic", TimeSpan.FromSeconds(5)));

        Assert.Equal(PrivateType.App.Speech.ParakeetEngine.MissingModelMessage, missing.Message);
        Assert.Empty(model.LoadedEngines);
    }

    private PrivateType.App.Speech.ParakeetEngine Engine(FakeSpeechModel model) => new(Record, _ => model);

    private void Record(string eventName, Exception? error, (string Name, object? Value)[]? details) => recorded.Add(eventName);
}
