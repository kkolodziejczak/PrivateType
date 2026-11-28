using PrivateType.Core.Settings;

namespace PrivateType.App.Settings;

internal static class CustomReadySound
{
    // Only a custom sound the saved settings don't already use is read and copied next to the settings.
    internal static bool IsNewlyChosen(PortableSettings saved, PortableSettings chosen) =>
        chosen.ReadySound == ReadySounds.Custom &&
        (chosen.CustomReadySoundPath != saved.CustomReadySoundPath || saved.ReadySound != ReadySounds.Custom);
}
