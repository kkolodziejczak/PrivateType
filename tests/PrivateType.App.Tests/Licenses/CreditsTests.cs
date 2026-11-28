using Xunit;
using PrivateType.App.Licenses;
using PrivateType.Core.Model;

namespace PrivateType.App.Tests.Licenses;

public sealed class CreditsTests
{
    [Fact]
    public void Credits_every_component_the_portable_release_ships_with_its_license()
    {
        var components = Credits.Declared.Components.ToDictionary(component => component.Name, component => component.License);

        Assert.Equal(
            new Dictionary<string, string>
            {
                ["ParakeetRuntime.Net"] = "MIT",
                ["System.IO.Abstractions"] = "MIT",
                ["NAudio"] = "MIT",
                [".NET runtime"] = ".NET Library License",
                ["Kokoro-82M"] = "Apache-2.0"
            },
            components);
        Assert.All(Credits.Declared.Components, component => Assert.False(string.IsNullOrWhiteSpace(component.Role)));
    }

    [Fact]
    public void Says_the_engine_is_a_port_of_NVIDIAs_code_without_shipping_it()
    {
        var engine = Credits.Declared.Components.Single(component => component.Name == "ParakeetRuntime.Net");

        Assert.Contains("C# port of parts of NVIDIA's NeMo-Speech.cpp (Apache-2.0)", engine.Includes);
    }

    [Fact]
    public void States_the_separately_downloaded_model_with_the_terms_the_model_catalog_links()
    {
        Assert.Equal($"{SpeechModelCatalog.Parakeet.LicenseName} (Parakeet)", Credits.Declared.ModelTerms);
    }

    [Fact]
    public void Opens_the_releases_page_for_the_complete_zip_in_the_default_browser()
    {
        var startInfo = ProjectLinks.CompleteZipBrowserStartInfo();

        Assert.Equal("https://github.com/kkolodziejczak/privatetype/releases", startInfo.FileName);
        Assert.True(startInfo.UseShellExecute);
    }
}
