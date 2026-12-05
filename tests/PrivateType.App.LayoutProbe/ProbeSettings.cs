using PrivateType.App.Audio;
using PrivateType.App.Settings;
using PrivateType.App.Speech;
using PrivateType.App;
using PrivateType.Core.Settings;

// The Settings window as the probes open it: a fixed microphone and the laptop's two graphics adapters, with the
// model loaded on the graphics card. No probe lists real devices, so every render is the same on every computer.
internal static class ProbeSettings
{
    public static IReadOnlyList<MicrophoneOption> Microphones { get; } = [new("default", "System default")];

    public static IReadOnlyList<GraphicsAdapter> Laptop { get; } =
        [new("Intel(R) UHD Graphics", IsIntegrated: true), new("NVIDIA GeForce MX450", IsIntegrated: false)];

    // The bubble that stays on screen at rest, which most bubble probes draw and drag.
    public static PortableSettings BubbleAlwaysShown { get; } = PortableSettings.Default with { ShowBubble = BubbleVisibilities.Always };

    public static ModelDeviceStatus RunningOnCard { get; } =
        ModelDeviceStatus.Of("GPU: NVIDIA GeForce MX450 (D3D12)", usingGpu: true, ModelDevices.Automatic, Laptop);

    public static SettingsWindow Window(
        PortableSettings settings,
        bool openVocabulary = false,
        string? notice = null,
        bool canChangeStartup = true,
        IReadOnlyList<MicrophoneOption>? microphones = null,
        ModelDeviceStatus? status = null) =>
        new(settings, microphones ?? Microphones, Laptop, status ?? RunningOnCard, openVocabulary, notice, canChangeStartup) { ShowInTaskbar = false };
}
