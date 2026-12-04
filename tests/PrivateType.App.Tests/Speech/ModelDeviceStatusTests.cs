using Xunit;
using PrivateType.App.Speech;
using PrivateType.Core.Settings;

namespace PrivateType.App.Tests.Speech;

public sealed class ModelDeviceStatusTests
{
    private static readonly GraphicsAdapter Card = new("NVIDIA GeForce MX450", IsIntegrated: false);
    private static readonly GraphicsAdapter Integrated = new("Intel(R) UHD Graphics", IsIntegrated: true);
    private static readonly IReadOnlyList<GraphicsAdapter> Laptop = [Integrated, Card];

    [Fact]
    public void Names_the_graphics_card_the_engine_runs_on()
    {
        var status = ModelDeviceStatus.Of("GPU: NVIDIA GeForce MX450 (D3D12)", usingGpu: true, ModelDevices.Automatic, Laptop);

        Assert.Equal(ModelDeviceState.Running, status.State);
        Assert.Equal("Now running on: NVIDIA GeForce MX450 graphics card", status.Text);
    }

    [Fact]
    public void Names_integrated_graphics_when_the_user_chose_them()
    {
        var status = ModelDeviceStatus.Of("GPU: Intel(R) UHD Graphics (D3D12)", usingGpu: true, ModelDevices.Adapter(Integrated.Name), Laptop);

        Assert.Equal("Now running on: Intel(R) UHD Graphics integrated graphics", status.Text);
    }

    [Fact]
    public void Says_processor_when_it_was_chosen()
    {
        var status = ModelDeviceStatus.Of("CPU (Avx2)", usingGpu: false, ModelDevices.Processor, Laptop);

        Assert.Equal(ModelDeviceState.Running, status.State);
        Assert.Equal("Now running on: processor", status.Text);
    }

    [Fact]
    public void Says_processor_without_a_warning_when_automatic_finds_only_integrated_graphics()
    {
        var status = ModelDeviceStatus.Of("CPU (Avx2)", usingGpu: false, ModelDevices.Automatic, [Integrated]);

        Assert.Equal(ModelDeviceState.Running, status.State);
        Assert.Equal("Now running on: processor", status.Text);
    }

    [Theory]
    [InlineData(ModelDevices.Automatic)]
    [InlineData("gpu:NVIDIA GeForce MX450")]
    // The chosen card is gone (a dock unplugged), so the processor runs in its place.
    [InlineData("gpu:AMD Radeon RX 7600")]
    public void Warns_when_a_graphics_card_was_expected_but_the_engine_runs_on_the_processor(string preference)
    {
        var status = ModelDeviceStatus.Of("CPU (Avx2)", usingGpu: false, preference, Laptop);

        Assert.Equal(ModelDeviceState.FellBack, status.State);
        Assert.Equal("Now running on: processor — the graphics card could not start", status.Text);
    }

    [Theory]
    [InlineData(ModelDevices.Automatic, "Not loaded — will use NVIDIA GeForce MX450 graphics card")]
    [InlineData(ModelDevices.Processor, "Not loaded — will use processor")]
    [InlineData("gpu:Intel(R) UHD Graphics", "Not loaded — will use Intel(R) UHD Graphics integrated graphics")]
    // An adapter that is gone (a dock unplugged) leaves the engine on the processor.
    [InlineData("gpu:AMD Radeon RX 7600", "Not loaded — will use processor")]
    public void Predicts_the_device_before_the_model_loads(string preference, string expected)
    {
        var status = ModelDeviceStatus.Of(backend: null, usingGpu: false, preference, Laptop);

        Assert.Equal(ModelDeviceState.NotLoaded, status.State);
        Assert.Equal(expected, status.Text);
    }

    [Fact]
    public void Predicts_the_processor_when_automatic_finds_only_integrated_graphics()
    {
        Assert.Equal("Not loaded — will use processor", ModelDeviceStatus.Of(null, false, ModelDevices.Automatic, [Integrated]).Text);
    }

    [Fact]
    public void Lists_automatic_then_the_processor_then_each_adapter_by_name()
    {
        var choices = ModelDeviceStatus.Choices(Laptop);

        Assert.Equal(
            [
                (ModelDevices.Automatic, "Automatic (fastest available)"),
                (ModelDevices.Processor, "Processor"),
                ("gpu:Intel(R) UHD Graphics", "Intel(R) UHD Graphics"),
                ("gpu:NVIDIA GeForce MX450", "NVIDIA GeForce MX450")
            ],
            choices);
    }

    [Fact]
    public void Keeps_a_saved_adapter_that_is_not_connected_now_in_the_list()
    {
        var choices = ModelDeviceStatus.Choices([Card], saved: "gpu:AMD Radeon RX 7600");

        Assert.Contains(("gpu:AMD Radeon RX 7600", "AMD Radeon RX 7600 (not connected)"), choices);
    }
}
