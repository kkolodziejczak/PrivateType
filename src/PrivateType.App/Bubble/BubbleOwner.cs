namespace PrivateType.App.Bubble;

// What the bubble shows and, for the loading card, which press it belongs to, kept in one place so a step
// that resumes late changes the bubble only when what it would change is still its own. Every change gets
// a new version, so a return to rest scheduled for something older is dropped. UI thread only.
internal sealed class BubbleOwner
{
    private enum Content
    {
        Ready,
        Loading,
        Dictation,
        Notice
    }

    private Content content = Content.Ready;
    private long loadingPress;
    private DateTimeOffset readableUntil;

    public int Version { get; private set; }

    public bool IsResting => content == Content.Ready;

    // The press whose model is still loading behind its card; a notice drawn over that card gives it back
    // once the notice has been read, while the press is still held. Null when no load is waiting.
    public long? LoadingOwedTo { get; private set; }

    public bool IsCurrent(int version) => version == Version;

    public bool ShowsLoadingFor(long press) => content == Content.Loading && loadingPress == press;

    public bool ShowsLoadingForAnotherPress(long press) => content == Content.Loading && loadingPress != press;

    public int ShowReady() => Show(Content.Ready);

    public int ShowLoading(long press)
    {
        loadingPress = press;
        LoadingOwedTo = press;
        return Show(Content.Loading);
    }

    public int ShowDictation() => Show(Content.Dictation);

    // A failure or "Not inserted" card, readable until the given time.
    public int ShowNotice(DateTimeOffset readableUntil)
    {
        var version = Show(Content.Notice);
        this.readableUntil = readableUntil;
        return version;
    }

    // The dictation came to rest: what it shows stays until the return to rest scheduled with this version.
    public int Rest() => ++Version;

    public void LoadEnded(long press)
    {
        if (LoadingOwedTo == press)
            LoadingOwedTo = null;
    }

    // How much longer a notice must stay up to be read; zero when no notice is shown.
    public TimeSpan ReadableFor(DateTimeOffset now) =>
        content == Content.Notice && readableUntil > now ? readableUntil - now : TimeSpan.Zero;

    private int Show(Content shown)
    {
        content = shown;
        return ++Version;
    }
}
