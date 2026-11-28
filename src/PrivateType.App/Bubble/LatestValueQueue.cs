namespace PrivateType.App.Bubble;

// Keeps only the newest value between renders, so a slow UI thread draws the latest state once
// instead of every state it missed. Enqueue says whether a render must be scheduled.
internal sealed class LatestValueQueue<T> where T : class
{
    private readonly object gate = new();
    private T? latest;
    private bool renderScheduled;

    public bool Enqueue(T value)
    {
        lock (gate)
        {
            latest = value;
            if (renderScheduled)
                return false;

            renderScheduled = true;
            return true;
        }
    }

    public bool TryTake(out T? value)
    {
        lock (gate)
        {
            value = latest;
            latest = null;
            renderScheduled = false;
            return value is not null;
        }
    }
}
