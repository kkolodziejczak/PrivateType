using PrivateType.Core.Settings;

namespace PrivateType.App.Speech;

internal enum ModelDeviceState
{
    Running,
    FellBack,
    NotLoaded
}

// The "Run model on" choices in Settings and the status line under them.
internal sealed record ModelDeviceStatus(ModelDeviceState State, string Text)
{
    // backend is the loaded engine's own name for its device ("GPU: NVIDIA GeForce MX450 (D3D12)" or
    // "CPU (Avx2)"), or null when the model isn't loaded; then the status says where it will load.
    public static ModelDeviceStatus Of(string? backend, bool usingGpu, string devicePreference, IReadOnlyList<GraphicsAdapter> adapters)
    {
        var expected = Expected(devicePreference, adapters);
        if (backend is null)
            return new(ModelDeviceState.NotLoaded, $"Not loaded — will use {Describe(expected)}");
        if (usingGpu)
            return new(ModelDeviceState.Running, $"Now running on: {Describe(adapters.FirstOrDefault(adapter => adapter.Name == GpuName(backend)) ?? new GraphicsAdapter(GpuName(backend), IsIntegrated: false))}");
        // A named adapter that isn't connected now was still wanted, so the processor is a fallback.
        return expected is null && ModelDevices.AdapterName(devicePreference) is null
            ? new(ModelDeviceState.Running, "Now running on: processor")
            : new(ModelDeviceState.FellBack, "Now running on: processor — the graphics card could not start");
    }

    // Automatic first, then the processor, then each adapter by name. A saved adapter that isn't
    // connected now stays listed, so opening Settings never changes the choice by itself.
    public static IReadOnlyList<(string Value, string Label)> Choices(IReadOnlyList<GraphicsAdapter> adapters, string? saved = null)
    {
        List<(string Value, string Label)> choices =
        [
            (ModelDevices.Automatic, "Automatic (fastest available)"),
            (ModelDevices.Processor, "Processor"),
            .. adapters.Select(adapter => (ModelDevices.Adapter(adapter.Name), adapter.Name))
        ];
        if (saved is not null && ModelDevices.AdapterName(saved) is { } missing && adapters.All(adapter => adapter.Name != missing))
            choices.Add((saved, $"{missing} (not connected)"));
        return choices;
    }

    // The adapter the engine should land on, or null for the processor. Automatic skips integrated graphics.
    private static GraphicsAdapter? Expected(string devicePreference, IReadOnlyList<GraphicsAdapter> adapters) =>
        devicePreference == ModelDevices.Processor ? null
        : ModelDevices.AdapterName(devicePreference) is { } name ? adapters.FirstOrDefault(adapter => adapter.Name == name)
        : adapters.FirstOrDefault(adapter => !adapter.IsIntegrated);

    private static string GpuName(string backend)
    {
        const string Prefix = "GPU: ", Suffix = " (D3D12)";
        var name = backend.StartsWith(Prefix, StringComparison.Ordinal) ? backend[Prefix.Length..] : backend;
        return name.EndsWith(Suffix, StringComparison.Ordinal) ? name[..^Suffix.Length] : name;
    }

    private static string Describe(GraphicsAdapter? adapter) => adapter switch
    {
        null => "processor",
        { IsIntegrated: true } => $"{adapter.Name} integrated graphics",
        _ => $"{adapter.Name} graphics card"
    };
}
