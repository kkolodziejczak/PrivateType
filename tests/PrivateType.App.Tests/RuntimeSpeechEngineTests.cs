using ParakeetRuntime.Net;
using Xunit;
using PrivateType.Core.Model;
using PrivateType.Core.Settings;
using PrivateType.App.Speech;

namespace PrivateType.App.Tests;

public sealed class RuntimeSpeechEngineTests
{
    // The in-process engine loads the Parakeet file PrivateType downloads, and ParakeetRuntime refuses
    // any file but its own pin. A package update that pins another file must update the download too.
    [Fact]
    public void Downloads_the_exact_Parakeet_file_the_runtime_package_loads()
    {
        var downloaded = SpeechModelCatalog.Parakeet.Manifest;
        var loaded = SpeechModel.Parakeet;

        Assert.Equal(loaded.Source, downloaded.DownloadUri);
        Assert.Equal(loaded.FileName, downloaded.FileName);
        Assert.Equal(loaded.Bytes, downloaded.ExpectedBytes);
        Assert.Equal(loaded.Sha256, downloaded.Sha256, ignoreCase: true);
    }

    [Fact]
    public void Keeps_the_model_on_the_processor_when_the_processor_is_chosen()
    {
        var options = PrivateType.App.Speech.RuntimeSpeechEngine.Options(ModelDevices.Processor);

        Assert.False(options.UseGpu);
        Assert.Null(options.GpuNameContains);
    }

    // Naming the adapter makes the engine use it even when it is integrated graphics.
    [Fact]
    public void Asks_the_engine_for_the_chosen_graphics_card_by_name()
    {
        var options = PrivateType.App.Speech.RuntimeSpeechEngine.Options(ModelDevices.Adapter("Intel(R) Arc(TM) Graphics"));

        Assert.True(options.UseGpu);
        Assert.Equal("Intel(R) Arc(TM) Graphics", options.GpuNameContains);
    }

    [Fact]
    public void Lets_the_engine_choose_the_graphics_card_when_set_to_automatic()
    {
        var options = PrivateType.App.Speech.RuntimeSpeechEngine.Options(ModelDevices.Automatic);

        Assert.True(options.UseGpu);
        Assert.Null(options.GpuNameContains);
    }
}
