namespace PrivateType.Core.Model;

// The one speech model PrivateType runs. Its file is the ParakeetRuntime package's own pinned
// file, so the package loads what PrivateType downloaded and verified.
public static class ParakeetModel
{
    public const string DisplayName = "Parakeet TDT 0.6B v3";

    public static ModelManifest Manifest { get; } = new(
        "parakeet-tdt-0.6b-v3-q8_0-541d1f9",
        new Uri("https://huggingface.co/nvidia/parakeet-tdt-0.6b-v3/resolve/541d1f99c6b0c3cd0b11a95167540bb8edefd82b/parakeet-tdt-0.6b-v3.q8_0.gguf"),
        "parakeet-tdt-0.6b-v3.q8_0.gguf",
        713975456L,
        "e3880d0aaaaf2c308ea2c35016b2b895c423eb3fda924c1b463d1c19b7f4d32e");

    public const string LicenseName = "CC-BY-4.0";

    public static Uri LicenseUri { get; } = new("https://creativecommons.org/licenses/by/4.0/");
}
