using Xunit;
using PrivateType.App.Bubble;

namespace PrivateType.App.Tests.Bubble;

// The bubble shows one thing at a time, for one press. A step that resumes late may change it only when
// what it would change is still its own.
public sealed class BubbleOwnerTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 29, 12, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan HoldTime = TimeSpan.FromSeconds(5);

    [Fact]
    public void A_release_takes_down_the_loading_card_of_its_own_press()
    {
        var owner = new BubbleOwner();
        owner.ShowLoading(press: 1);

        Assert.True(owner.ShowsLoadingFor(1));
    }

    [Fact]
    public void An_older_release_does_not_take_down_a_newer_press_loading_card()
    {
        var owner = new BubbleOwner();
        owner.ShowLoading(press: 1);
        owner.ShowReady();
        owner.ShowLoading(press: 2);

        Assert.False(owner.ShowsLoadingFor(1));
    }

    // An older dictation still finishing must not cover a newer press's loading card with "Transcribing".
    [Fact]
    public void Knows_when_the_loading_card_belongs_to_another_press()
    {
        var owner = new BubbleOwner();
        owner.ShowLoading(press: 2);

        Assert.True(owner.ShowsLoadingForAnotherPress(1));
        Assert.False(owner.ShowsLoadingForAnotherPress(2));
        owner.ShowDictation();
        Assert.False(owner.ShowsLoadingForAnotherPress(1));
    }

    // An earlier dictation's failure drawn over a newer press's loading card stays readable.
    [Fact]
    public void A_card_drawn_over_the_loading_card_is_not_taken_down_as_the_loading_card()
    {
        var owner = new BubbleOwner();
        owner.ShowLoading(press: 2);

        owner.ShowNotice(Now + HoldTime);

        Assert.False(owner.ShowsLoadingFor(2));
    }

    [Fact]
    public void Once_its_dictation_shows_the_loading_card_is_gone()
    {
        var owner = new BubbleOwner();
        owner.ShowLoading(press: 1);

        owner.ShowDictation();

        Assert.False(owner.ShowsLoadingFor(1));
    }

    [Fact]
    public void A_notice_stays_readable_for_its_hold_time_and_through_the_dictation_coming_to_rest()
    {
        var owner = new BubbleOwner();
        owner.ShowNotice(Now + HoldTime);

        owner.Rest();

        Assert.Equal(HoldTime - TimeSpan.FromSeconds(1), owner.ReadableFor(Now + TimeSpan.FromSeconds(1)));
        Assert.Equal(TimeSpan.Zero, owner.ReadableFor(Now + HoldTime));
    }

    // Whatever replaces a notice takes its reading time with it, so a later rest is not held up by it.
    [Theory]
    [InlineData("loading")]
    [InlineData("dictation")]
    [InlineData("ready")]
    public void A_notice_replaced_by_anything_else_no_longer_holds_the_bubble(string replacement)
    {
        var owner = new BubbleOwner();
        owner.ShowNotice(Now + HoldTime);

        Show(owner, replacement);

        Assert.Equal(TimeSpan.Zero, owner.ReadableFor(Now));
    }

    [Theory]
    [InlineData("ready", true)]
    [InlineData("loading", false)]
    [InlineData("dictation", false)]
    [InlineData("notice", false)]
    public void Only_the_ready_bubble_is_at_rest(string shown, bool resting)
    {
        var owner = new BubbleOwner();

        Show(owner, shown);

        Assert.Equal(resting, owner.IsResting);
    }

    // A return to rest scheduled for what was shown is dropped once anything newer is shown or rests.
    [Theory]
    [InlineData("ready")]
    [InlineData("loading")]
    [InlineData("dictation")]
    [InlineData("notice")]
    [InlineData("rest")]
    public void Anything_newer_makes_an_earlier_return_to_rest_stale(string newer)
    {
        var owner = new BubbleOwner();
        var version = owner.ShowNotice(Now + HoldTime);
        Assert.True(owner.IsCurrent(version));

        Show(owner, newer);

        Assert.False(owner.IsCurrent(version));
    }

    // A notice shown while a press still waits for its model owes that press its loading card back.
    [Fact]
    public void A_press_still_loading_gets_its_loading_card_back_after_a_notice()
    {
        var owner = new BubbleOwner();
        owner.ShowLoading(press: 2);
        owner.ShowNotice(Now + HoldTime);

        Assert.Equal(2, owner.LoadingOwedTo);
    }

    [Fact]
    public void A_finished_load_is_no_longer_owed_its_card()
    {
        var owner = new BubbleOwner();
        owner.ShowLoading(press: 2);

        owner.LoadEnded(press: 1);
        Assert.Equal(2, owner.LoadingOwedTo);
        owner.LoadEnded(press: 2);
        Assert.Null(owner.LoadingOwedTo);
    }

    private static void Show(BubbleOwner owner, string shown)
    {
        _ = shown switch
        {
            "ready" => owner.ShowReady(),
            "loading" => owner.ShowLoading(press: 9),
            "dictation" => owner.ShowDictation(),
            "notice" => owner.ShowNotice(Now + HoldTime),
            _ => owner.Rest()
        };
    }
}
