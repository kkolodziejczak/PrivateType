using PrivateType.App.Interop;

namespace PrivateType.App.Licenses;

// The project's public pages, written once. A screen that tells the person to get the complete portable ZIP
// (Licenses without its texts) names the action in these words and links here.
internal static class ProjectLinks
{
    public const string GetCompleteZipAction = "Get the complete ZIP";

    public static Uri Repository { get; } = new("https://github.com/kkolodziejczak/privatetype");

    public static Uri Releases { get; } = new("https://github.com/kkolodziejczak/privatetype/releases");

    public static void GetCompleteZip() => ShellLauncher.Open(Releases.AbsoluteUri);

    public static void OpenRepository() => ShellLauncher.Open(Repository.AbsoluteUri);
}

// Windows pages the app sends the person to, written once beside the project's own.
internal static class SystemLinks
{
    // Windows' microphone privacy page, and the words of the fix that sends the person there.
    public const string MicrophoneSettingsAction = "Microphone settings";
    public const string MicrophoneFix = "Check that a microphone is connected and that Windows lets apps use it, then try again.";

    public static Uri MicrophonePrivacy { get; } = new("ms-settings:privacy-microphone");

    public static void OpenMicrophoneSettings() => ShellLauncher.Open(MicrophonePrivacy.OriginalString);
}
