using ParakeetRuntime.Net;
using Xunit;
using PrivateType.App.Speech;
using PrivateType.Core.Model;

namespace PrivateType.App.Tests.Speech;

public sealed class ParakeetEngineTests
{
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
    // Naming the adapter makes the engine use it even when it is integrated graphics; Automatic lets the engine choose.
    [Theory]
    [InlineData("processor", false, null)]
    [InlineData("gpu:Intel(R) Arc(TM) Graphics", true, "Intel(R) Arc(TM) Graphics")]
    [InlineData("automatic", true, null)]
    public async Task Loads_the_downloaded_file_on_the_chosen_device(string devicePreference, bool useGpu, string? gpuNameContains)
    {
        var modelPath = Path.Combine(Directory.CreateTempSubdirectory("privatetype-engine-").FullName, ParakeetModel.Manifest.FileName);
        File.WriteAllBytes(modelPath, []);
        (string Path, SpeechEngineOptions Options)? requested = null;
        using var engine = new PrivateType.App.Speech.ParakeetEngine((_, _, _) => { }, (path, options, _) =>
        {
            requested = (path, options);
            throw new StoppedBeforeLoadingException();
        });
        try
        {
            await Assert.ThrowsAsync<StoppedBeforeLoadingException>(() => engine.StartAsync(modelPath, devicePreference, TimeSpan.FromSeconds(5)));
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(modelPath)!, recursive: true);
        }

        var (path, options) = Assert.NotNull(requested);
        Assert.Equal(modelPath, path);
        Assert.Equal(useGpu, options.UseGpu);
        Assert.Equal(gpuNameContains, options.GpuNameContains);
        Assert.False(engine.IsReady);
    }

    // A real load needs the real model, so the test's loader stops once it has seen the request.
    private sealed class StoppedBeforeLoadingException : Exception;
}
