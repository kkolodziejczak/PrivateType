using Xunit;
using PrivateType.App.Bubble;

namespace PrivateType.App.Tests.Bubble;

// What a dictation shows, waiting for the UI thread: a busy UI thread may skip recording frames, but never a
// state the user must see, such as "Not inserted" just before the dictation comes to rest.
public sealed class PresentationQueueTests
{
    private sealed record Shown(string Name, bool IsFrame);

    private static PresentationQueue<Shown> NewQueue() => new(shown => shown.IsFrame);

    [Fact]
    public void A_busy_ui_thread_draws_only_the_newest_recording_frame()
    {
        var queue = NewQueue();
        queue.Enqueue(new Shown("frame 1", IsFrame: true));
        queue.Enqueue(new Shown("frame 2", IsFrame: true));

        Assert.Equal(["frame 2"], queue.TakeAll().Select(shown => shown.Name));
    }

    [Fact]
    public void A_card_the_user_must_see_is_drawn_before_the_rest_that_follows_it()
    {
        var queue = NewQueue();
        queue.Enqueue(new Shown("frame", IsFrame: true));
        queue.Enqueue(new Shown("not inserted", IsFrame: false));
        queue.Enqueue(new Shown("ready", IsFrame: false));

        Assert.Equal(["not inserted", "ready"], queue.TakeAll().Select(shown => shown.Name));
    }

    [Fact]
    public void Asks_for_one_render_per_batch_and_again_after_it_is_drawn()
    {
        var queue = NewQueue();

        Assert.True(queue.Enqueue(new Shown("frame 1", IsFrame: true)));
        Assert.False(queue.Enqueue(new Shown("error", IsFrame: false)));
        Assert.Equal(["error"], queue.TakeAll().Select(shown => shown.Name));
        Assert.Empty(queue.TakeAll());
        Assert.True(queue.Enqueue(new Shown("frame 2", IsFrame: true)));
    }
}
