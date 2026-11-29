namespace PrivateType.App.Bubble;

// What a dictation shows, waiting for the UI thread. A frame (live recording) is replaced by whatever comes
// next, so a slow UI thread draws only the newest one; every other state is kept and drawn in order, so a
// card the user must read is never skipped. Enqueue says whether a render must be scheduled.
internal sealed class PresentationQueue<T>(Func<T, bool> isFrame) where T : class
{
    private readonly object gate = new();
    private readonly List<T> pending = [];
    private bool renderScheduled;

    public bool Enqueue(T value)
    {
        lock (gate)
        {
            if (pending.Count > 0 && isFrame(pending[^1]))
                pending[^1] = value;
            else
                pending.Add(value);
            if (renderScheduled)
                return false;

            renderScheduled = true;
            return true;
        }
    }

    public IReadOnlyList<T> TakeAll()
    {
        lock (gate)
        {
            var all = pending.ToArray();
            pending.Clear();
            renderScheduled = false;
            return all;
        }
    }
}
