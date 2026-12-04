using System.Threading.Channels;
using Xunit;
using PrivateType.App.Speech;
using PrivateType.Core.Dictation;

namespace PrivateType.App.Tests.Speech;

public sealed class HeldAudioRecognizerTests
{
    private const int SamplesPerSecond = 16_000;
    private static readonly TimeSpan PreviewInterval = TimeSpan.FromMilliseconds(10);

    // The bubble shows only the last few lines, so a preview covers the latest 20 seconds; the final pass covers all of it.
    [Fact]
    public async Task Previews_only_the_latest_twenty_seconds_and_commits_the_whole_hold()
    {
        var engine = new FakeEngine();
        var ticks = new PreviewTicks();
        await using var recognizer = new HeldAudioRecognizer(engine.TranscribeAsync, PreviewInterval, waitForPreview: ticks.WaitAsync);
        await recognizer.StartAsync(CancellationToken.None);
        var updates = CollectAsync(recognizer);

        // Two seconds of older speech, the second of them in the same frame as the latest twenty seconds.
        await recognizer.PushPcmAsync(Constant(8_192, SamplesPerSecond), CancellationToken.None);
        await recognizer.PushPcmAsync(Constant(8_192, SamplesPerSecond).Concat(Constant(-16_384, 20 * SamplesPerSecond)).ToArray(), CancellationToken.None);
        await ticks.TickAsync();
        await recognizer.CompleteAsync(CancellationToken.None);

        Assert.Equal([false, true], (await updates).Select(update => update.IsFinal));
        var preview = engine.Received[0];
        Assert.Equal(20 * SamplesPerSecond, preview.Length);
        Assert.All(preview, sample => Assert.Equal(-0.5f, sample));
        var final = engine.Received[1];
        Assert.Equal(22 * SamplesPerSecond, final.Length);
        Assert.All(final[..(2 * SamplesPerSecond)], sample => Assert.Equal(0.25f, sample));
        Assert.Equal(preview, final[(2 * SamplesPerSecond)..]);
    }

    // On the processor a preview covers less speech, so it ends before the next one is due; the final pass still covers all of it.
    [Fact]
    public async Task On_the_processor_previews_only_the_latest_eight_seconds_and_commits_the_whole_hold()
    {
        var engine = new FakeEngine();
        var ticks = new PreviewTicks();
        await using var recognizer = new HeldAudioRecognizer(engine.TranscribeAsync, PreviewInterval, waitForPreview: ticks.WaitAsync,
            runsOnProcessor: () => true);
        await recognizer.StartAsync(CancellationToken.None);
        var updates = CollectAsync(recognizer);

        await recognizer.PushPcmAsync(Constant(8_192, 2 * SamplesPerSecond), CancellationToken.None);
        await recognizer.PushPcmAsync(Constant(-16_384, 8 * SamplesPerSecond), CancellationToken.None);
        await ticks.TickAsync();
        await recognizer.CompleteAsync(CancellationToken.None);

        Assert.Equal([false, true], (await updates).Select(update => update.IsFinal));
        var preview = engine.Received[0];
        Assert.Equal(8 * SamplesPerSecond, preview.Length);
        Assert.All(preview, sample => Assert.Equal(-0.5f, sample));
        Assert.Equal(10 * SamplesPerSecond, engine.Received[1].Length);
    }

    [Fact]
    public async Task Transcribes_the_whole_hold_once_on_completion_as_16_kHz_float_samples()
    {
        var engine = new FakeEngine(_ => "Hello from the runtime.");
        await using var recognizer = new HeldAudioRecognizer(engine.TranscribeAsync);
        await recognizer.StartAsync(CancellationToken.None);
        var updates = CollectAsync(recognizer);

        for (var frame = 0; frame < 3; frame++)
            await recognizer.PushPcmAsync(Pcm(amplitude: 16_384), CancellationToken.None);
        Assert.Equal(0, engine.Count);
        await recognizer.CompleteAsync(CancellationToken.None);

        var update = Assert.Single(await updates);
        Assert.Equal("Hello from the runtime.", update.Text);
        Assert.True(update.IsFinal);
        var samples = Assert.Single(engine.Received);
        Assert.Equal(3 * 1_600, samples.Length);
        Assert.Equal(0.5f, samples[0]);
        Assert.Equal(-0.5f, samples[1]);
    }

    [Fact]
    public async Task Keeps_every_frame_recorded_before_the_local_engine_was_ready()
    {
        var engineReady = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var received = new List<int>();
        await using var recognizer = new HeldAudioRecognizer(async (samples, _) =>
        {
            await engineReady.Task;
            received.Add(samples.Length);
            return "Spoken while loading.";
        });
        var updates = CollectAsync(recognizer);

        for (var frame = 0; frame < 5; frame++)
            await recognizer.PushPcmAsync(Pcm(amplitude: 8_000), CancellationToken.None);
        var completed = recognizer.CompleteAsync(CancellationToken.None);
        Assert.False(completed.IsCompleted);
        engineReady.SetResult();
        await completed;

        Assert.Equal("Spoken while loading.", Assert.Single(await updates).Text);
        Assert.Equal(5 * 1_600, Assert.Single(received));
    }

    [Fact]
    public async Task Skips_the_engine_for_an_empty_hold()
    {
        var engine = new FakeEngine();
        await using var recognizer = new HeldAudioRecognizer(engine.TranscribeAsync);
        var updates = CollectAsync(recognizer);

        await recognizer.CompleteAsync(CancellationToken.None);

        Assert.Equal(string.Empty, Assert.Single(await updates).Text);
        Assert.Equal(0, engine.Count);
    }

    [Fact]
    public async Task Surfaces_an_engine_error_to_both_completion_and_updates()
    {
        await using var recognizer = new HeldAudioRecognizer((_, _) => throw new InvalidOperationException("The engine failed."));
        var updates = CollectAsync(recognizer);
        await recognizer.PushPcmAsync(new byte[] { 1, 2 }, CancellationToken.None);

        await Assert.ThrowsAsync<InvalidOperationException>(() => recognizer.CompleteAsync(CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() => updates);
    }

    [Fact]
    public async Task Still_finishes_the_text_after_the_local_engine_fails_a_preview()
    {
        var calls = 0;
        var ticks = new PreviewTicks();
        await using var recognizer = new HeldAudioRecognizer((_, _) =>
        {
            if (Interlocked.Increment(ref calls) > 1)
                return Task.FromResult("Final text.");
            // For example the model file, which the engine rereads after losing the graphics card.
            throw new IOException("The model file is in use.");
        }, PreviewInterval, waitForPreview: ticks.WaitAsync);
        await recognizer.StartAsync(CancellationToken.None);
        var updates = CollectAsync(recognizer);

        await recognizer.PushPcmAsync(new byte[32_000], CancellationToken.None);
        // Exactly one preview runs and fails before the release.
        await ticks.TickAsync();
        await recognizer.CompleteAsync(CancellationToken.None);

        Assert.Equal("Final text.", Assert.Single(await updates).Text);
    }

    [Fact]
    public async Task Release_starts_the_final_pass_without_waiting_for_a_preview_still_running()
    {
        var previewStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var previewMayFinish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        await using var recognizer = new HeldAudioRecognizer(async (_, _) =>
        {
            if (Interlocked.Increment(ref calls) > 1)
                return "Final text.";
            previewStarted.SetResult();
            await previewMayFinish.Task;
            return "Late preview.";
        }, TimeSpan.FromMilliseconds(10));
        await recognizer.StartAsync(CancellationToken.None);
        var updates = CollectAsync(recognizer);

        await recognizer.PushPcmAsync(new byte[32_000], CancellationToken.None);
        await previewStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        try
        {
            await recognizer.CompleteAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));
        }
        finally
        {
            previewMayFinish.SetResult();
        }

        Assert.Equal("Final text.", Assert.Single(await updates).Text);
    }

    [Fact]
    public async Task Each_preview_covers_the_speech_so_far_then_one_final_pass_commits_it()
    {
        var engine = new FakeEngine();
        var ticks = new PreviewTicks();
        await using var recognizer = new HeldAudioRecognizer(engine.TranscribeAsync, PreviewInterval, waitForPreview: ticks.WaitAsync);
        await recognizer.StartAsync(CancellationToken.None);
        var updates = CollectAsync(recognizer);

        await recognizer.PushPcmAsync(Constant(8_192, SamplesPerSecond / 2), CancellationToken.None);
        await ticks.TickAsync();
        await recognizer.PushPcmAsync(Constant(-16_384, SamplesPerSecond / 2), CancellationToken.None);
        await ticks.TickAsync();
        await recognizer.CompleteAsync(CancellationToken.None);

        Assert.Equal([("pass 1", false), ("pass 2", false), ("pass 3", true)], (await updates).Select(update => (update.Text, update.IsFinal)));
        var firstPreview = engine.Received[0];
        var laterPreview = engine.Received[1];
        Assert.Equal(SamplesPerSecond / 2, firstPreview.Length);
        Assert.All(firstPreview, sample => Assert.Equal(0.25f, sample));
        Assert.Equal(SamplesPerSecond, laterPreview.Length);
        Assert.Equal(firstPreview, laterPreview[..firstPreview.Length]);
        Assert.All(laterPreview[firstPreview.Length..], sample => Assert.Equal(-0.5f, sample));
        Assert.Equal(laterPreview, engine.Received[2]);
    }

    [Fact]
    public async Task Previews_while_held_once_half_a_second_of_new_speech_has_arrived()
    {
        var engine = new FakeEngine();
        var ticks = new PreviewTicks();
        await using var recognizer = new HeldAudioRecognizer(engine.TranscribeAsync, PreviewInterval, waitForPreview: ticks.WaitAsync);
        await recognizer.StartAsync(CancellationToken.None);
        await using var updates = recognizer.ReadUpdatesAsync(CancellationToken.None).GetAsyncEnumerator();

        await recognizer.PushPcmAsync(Constant(8_192, SamplesPerSecond / 2 - 1), CancellationToken.None);
        await ticks.TickAsync();
        Assert.Equal(0, engine.Count);

        await recognizer.PushPcmAsync(Constant(8_192, 1), CancellationToken.None);
        await ticks.TickAsync();
        Assert.Equal(SamplesPerSecond / 2, Assert.Single(engine.Received).Length);
        Assert.True(await updates.MoveNextAsync());
        Assert.Equal(("pass 1", false), (updates.Current.Text, updates.Current.IsFinal));

        await recognizer.CompleteAsync(CancellationToken.None);
        Assert.True(await updates.MoveNextAsync());
        Assert.True(updates.Current.IsFinal);
    }

    // The given 16-bit sample, repeated.
    private static byte[] Constant(short sample, int samples)
    {
        var pcm = new byte[samples * 2];
        for (var index = 0; index < samples; index++)
            BitConverter.TryWriteBytes(pcm.AsSpan(index * 2), sample);
        return pcm;
    }

    // 100 ms of a square wave at the given amplitude.
    private static byte[] Pcm(short amplitude)
    {
        var pcm = new byte[3_200];
        for (var sample = 0; sample < pcm.Length / 2; sample++)
            BitConverter.TryWriteBytes(pcm.AsSpan(sample * 2), sample % 2 == 0 ? amplitude : (short)-amplitude);
        return pcm;
    }

    private static async Task<List<TranscriptUpdate>> CollectAsync(HeldAudioRecognizer recognizer)
    {
        var updates = new List<TranscriptUpdate>();
        await foreach (var update in recognizer.ReadUpdatesAsync(CancellationToken.None))
            updates.Add(update);
        return updates;
    }

    // Answers pass N with "pass N", or with respond(N), and keeps a copy of the samples it was given.
    private sealed class FakeEngine(Func<int, string>? respond = null)
    {
        private readonly List<float[]> received = [];

        public int Count
        {
            get
            {
                lock (received)
                    return received.Count;
            }
        }

        public IReadOnlyList<float[]> Received
        {
            get
            {
                lock (received)
                    return received.ToList();
            }
        }

        public Task<string> TranscribeAsync(float[] samples, CancellationToken cancellationToken)
        {
            int pass;
            lock (received)
            {
                received.Add(samples.ToArray());
                pass = received.Count;
            }
            return Task.FromResult(respond?.Invoke(pass) ?? $"pass {pass}");
        }
    }

    // The preview interval, elapsing only when the test says so.
    private sealed class PreviewTicks
    {
        private readonly Channel<TaskCompletionSource> waits = Channel.CreateUnbounded<TaskCompletionSource>();
        private TaskCompletionSource? waiting;

        public Task WaitAsync(TimeSpan interval, CancellationToken cancellationToken)
        {
            var wait = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            cancellationToken.Register(() => wait.TrySetCanceled(cancellationToken));
            waits.Writer.TryWrite(wait);
            return wait.Task;
        }

        // Ends one interval, then waits until the recognizer has acted on it and waits for the next.
        public async Task TickAsync()
        {
            var wait = waiting ?? await NextWaitAsync();
            wait.SetResult();
            waiting = await NextWaitAsync();
        }

        private async Task<TaskCompletionSource> NextWaitAsync() =>
            await waits.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
    }
}
