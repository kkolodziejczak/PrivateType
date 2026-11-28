using System.Diagnostics;

namespace PrivateType.App.Licenses;

// The project's public pages, written once. A screen that tells the person to get the complete portable ZIP
// (Licenses without its texts) names the action in these words and links here.
internal static class ProjectLinks
{
    public const string GetCompleteZipAction = "Get the complete ZIP";

    public static Uri Releases { get; } = new("https://github.com/kkolodziejczak/privatetype/releases");

    public static ProcessStartInfo CompleteZipBrowserStartInfo() => new(Releases.AbsoluteUri) { UseShellExecute = true };

    public static void GetCompleteZip() => Process.Start(CompleteZipBrowserStartInfo());
}

// Windows pages the app sends the person to, written once beside the project's own.
internal static class SystemLinks
{
    // Windows' microphone privacy page, and the words of the fix that sends the person there.
    public const string MicrophoneSettingsAction = "Microphone settings";
    public const string MicrophoneFix = "Check that a microphone is connected and that Windows lets apps use it, then try again.";

    public static Uri MicrophonePrivacy { get; } = new("ms-settings:privacy-microphone");

    public static ProcessStartInfo MicrophonePrivacyStartInfo() => new(MicrophonePrivacy.OriginalString) { UseShellExecute = true };

    public static void OpenMicrophoneSettings() => Process.Start(MicrophonePrivacyStartInfo());
}
