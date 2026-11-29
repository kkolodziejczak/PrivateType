namespace PrivateType.Core.Dictation;

public sealed class DictationSessionCoordinator : IAsyncDisposable
{
    // Takes the caller's number for the press the session is created for.
    private readonly Func<long, DictationSession> createSession;
    private readonly object commandLock = new();
    private Task commands = Task.CompletedTask;
    private DictationSession? activeSession;
    // Completed when the active session is finished; replaced, under commandLock, for each new session.
    private TaskCompletionSource sessionEnded = new();
    private long activeHoldGeneration;
    private long holdGeneration;
    private bool hotkeyHeld;
    private bool disposed;

    public DictationSessionCoordinator(Func<DictationSession> createSession)
        : this(_ => createSession())
    {
    }

    public DictationSessionCoordinator(Func<long, DictationSession> createSession)
    {
        this.createSession = createSession;
    }

    public bool IsRecording
    {
        get
        {
            lock (commandLock)
                return !disposed && hotkeyHeld && activeHoldGeneration == holdGeneration &&
                    activeSession?.State == DictationState.Recording;
        }
    }

    // Called under commandLock.
    private bool IsCurrentHold(long generation) =>
        hotkeyHeld && generation == holdGeneration && activeSession is null && !disposed;

    // press is the caller's number for this hold; the session created for it receives it.
    public Task HoldAsync(long press = 0)
    {
        lock (commandLock)
        {
            ThrowIfDisposed();
            hotkeyHeld = true;
            var generation = ++holdGeneration;
            return EnqueueLocked(() => StartIfHeldAsync(generation, press));
        }
    }

    public Task ReleaseAsync()
    {
        lock (commandLock)
        {
            if (disposed)
                return Task.CompletedTask;

            hotkeyHeld = false;
            return EnqueueLocked(FinishActiveSessionAsync);
        }
    }

    // No hold or release is queued, and no dictation is recording or finalizing.
    public bool IsIdle
    {
        get
        {
            lock (commandLock)
                return commands.IsCompleted && activeSession is null;
        }
    }

    // Completes once the coordinator is idle. A dictation still held counts until it is released and
    // finished, so whatever waits here never takes the engine from under a recording.
    public async Task WhenIdleAsync()
    {
        while (true)
        {
            Task queued, ended;
            lock (commandLock)
            {
                if (commands.IsCompleted && activeSession is null)
                    return;
                queued = commands;
                ended = activeSession is null ? Task.CompletedTask : sessionEnded.Task;
            }
            // A failed command is reported by whoever queued it; here it only means that command is over.
            await Task.WhenAll(queued, ended).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    public async ValueTask DisposeAsync()
    {
        Task finish;
        lock (commandLock)
        {
            if (disposed)
                return;

            disposed = true;
            hotkeyHeld = false;
            finish = EnqueueLocked(FinishActiveSessionAsync);
        }

        // The UI thread may block on this during shutdown; never resume on its context.
        await finish.ConfigureAwait(false);
    }

    private Task EnqueueLocked(Func<Task> command)
    {
        commands = commands.ContinueWith(
            _ => command(),
            CancellationToken.None,
            // Publish the queued task before a command can enqueue fault cleanup.
            TaskContinuationOptions.None,
            TaskScheduler.Default).Unwrap();
        return commands;
    }

    // Starts a dictation only for the hold that queued it, and only while that hold is still the current
    // one: a hold released (or replaced) before its turn starts nothing, so it cannot take a newer press's
    // place. The session keeps its own hold's generation, so its failure never cancels a newer press.
    private async Task StartIfHeldAsync(long sessionHoldGeneration, long press)
    {
        lock (commandLock)
        {
            if (!IsCurrentHold(sessionHoldGeneration))
                return;
        }
        var session = createSession(press);
        session.Faulted += _ => QueueFaultCleanup(session, sessionHoldGeneration);
        lock (commandLock)
        {
            activeSession = session;
            activeHoldGeneration = sessionHoldGeneration;
            sessionEnded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        try
        {
            await session.StartAsync();
        }
        catch
        {
            await FinishSessionAsync(session);
        }
    }

    private void QueueFaultCleanup(DictationSession session, long sessionHoldGeneration)
    {
        lock (commandLock)
        {
            if (activeHoldGeneration == sessionHoldGeneration && holdGeneration == sessionHoldGeneration)
                hotkeyHeld = false;
            _ = EnqueueLocked(() => FinishSessionAsync(session));
        }
    }

    private Task FinishActiveSessionAsync()
    {
        return activeSession is null ? Task.CompletedTask : FinishSessionAsync(activeSession);
    }

    private async Task FinishSessionAsync(DictationSession session)
    {
        if (!ReferenceEquals(activeSession, session))
            return;

        try
        {
            await session.StopAsync();
        }
        finally
        {
            await session.DisposeAsync();
            TaskCompletionSource? ended = null;
            lock (commandLock)
            {
                if (ReferenceEquals(activeSession, session))
                {
                    activeSession = null;
                    activeHoldGeneration = 0;
                    ended = sessionEnded;
                }
            }
            ended?.TrySetResult();
        }
    }

    private void ThrowIfDisposed()
    {
        if (disposed)
            throw new ObjectDisposedException(nameof(DictationSessionCoordinator));
    }
}
