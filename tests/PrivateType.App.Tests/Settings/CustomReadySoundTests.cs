using Xunit;
using PrivateType.App.Settings;
using PrivateType.Core.Settings;

namespace PrivateType.App.Tests.Settings;

public sealed class CustomReadySoundTests
{
    private static readonly PortableSettings SavedCustom = PortableSettings.Default with { ReadySound = ReadySounds.Custom, CustomReadySoundPath = @"C:\sounds\a.wav" };

    [Fact]
    public void Switching_to_a_custom_sound_is_a_new_choice() =>
        Assert.True(CustomReadySound.IsNewlyChosen(SavedCustom with { ReadySound = ReadySounds.Ping }, SavedCustom));

    [Fact]
    public void Choosing_another_custom_file_is_a_new_choice() =>
        Assert.True(CustomReadySound.IsNewlyChosen(SavedCustom, SavedCustom with { CustomReadySoundPath = @"C:\sounds\b.wav" }));

    [Fact]
    public void Keeping_the_saved_custom_file_is_not_a_new_choice() =>
        Assert.False(CustomReadySound.IsNewlyChosen(SavedCustom, SavedCustom));

    [Fact]
    public void A_built_in_sound_is_never_a_new_custom_choice() =>
        Assert.False(CustomReadySound.IsNewlyChosen(SavedCustom, SavedCustom with { ReadySound = ReadySounds.Bell, CustomReadySoundPath = @"C:\sounds\b.wav" }));
}
