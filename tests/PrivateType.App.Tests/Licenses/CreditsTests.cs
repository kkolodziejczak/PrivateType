using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Documents;
using System.Windows.Automation.Provider;
using Xunit;
using PrivateType.App.Licenses;
using PrivateType.Core.Model;

namespace PrivateType.App.Tests.Licenses;

[Collection(OpenedLinksCollection.Name)]
public sealed class CreditsTests
{
    // These are the licenses the credits declare. That the ZIP ships nothing these credits leave out, at the
    // credited versions, and every license text they name, is checked on the built ZIP by Test-PortableRelease.ps1.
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
                ["Kokoro-82M"] = "Apache-2.0",
                ["Octicons"] = "MIT"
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
        Assert.Equal($"{ParakeetModel.LicenseName} (Parakeet)", Credits.Declared.ModelTerms);
    }

    [Fact]
    public void Names_each_group_once_and_the_one_separately_downloaded_model()
    {
        var text = string.Empty;
        OpenedLinks.While(() =>
        {
            var window = new OpenSourceLicensesWindow(Path.Combine(Path.GetTempPath(), $"privatetype-no-licenses-{Guid.NewGuid():N}"));
            text = new TextRange(window.Page.ContentStart, window.Page.ContentEnd).Text;
            window.Close();
        });

        var groups = Credits.Declared.Components.Select(component => component.Group.ToUpperInvariant()).ToHashSet();
        var headings = text.Split('\n').Select(line => line.TrimEnd('\r')).Where(groups.Contains);
        Assert.Equal(["SPEECH", "AUDIO", "RUNTIME", "SPOKEN CUES", "ICONS"], headings);
        Assert.Contains($"Not part of PrivateType: the NVIDIA speech model. You download it separately, under its own terms: {Credits.Declared.ModelTerms}.", text);
    }

    [Fact]
    public void Get_the_complete_ZIP_opens_the_releases_page_in_the_default_browser()
    {
        var noLicensesFolder = Path.Combine(Path.GetTempPath(), $"privatetype-no-licenses-{Guid.NewGuid():N}");

        var opened = OpenedLinks.While(() =>
        {
            var window = new OpenSourceLicensesWindow(noLicensesFolder);
            Assert.Equal(Visibility.Visible, window.GetCompleteZipButton.Visibility);
            ((IInvokeProvider)new ButtonAutomationPeer(window.GetCompleteZipButton)).Invoke();
            window.Close();
        });

        var link = Assert.Single(opened);
        Assert.Equal("https://github.com/kkolodziejczak/privatetype/releases", link.FileName);
        Assert.True(link.UseShellExecute);
    }
}
