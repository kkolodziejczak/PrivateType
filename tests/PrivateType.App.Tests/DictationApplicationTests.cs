using Xunit;

namespace PrivateType.App.Tests;

public sealed class DictationApplicationTests
{
    [Fact]
    public void A_notice_far_from_closing_is_checked_again_after_one_poll() =>
        Assert.Equal(DictationApplication.NoticeHoverPoll, DictationApplication.NextNoticeCheck(TimeSpan.FromSeconds(5)));

    [Fact]
    public void A_notice_closing_within_one_poll_is_checked_when_it_closes() =>
        Assert.Equal(TimeSpan.FromMilliseconds(100), DictationApplication.NextNoticeCheck(TimeSpan.FromMilliseconds(100)));

    [Fact]
    public void A_notice_past_its_close_time_is_still_checked_after_one_poll()
    {
        Assert.Equal(DictationApplication.NoticeHoverPoll, DictationApplication.NextNoticeCheck(TimeSpan.Zero));
        Assert.Equal(DictationApplication.NoticeHoverPoll, DictationApplication.NextNoticeCheck(TimeSpan.FromMilliseconds(-40)));
    }
}
