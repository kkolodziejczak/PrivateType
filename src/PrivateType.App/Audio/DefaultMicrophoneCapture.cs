using NAudio.CoreAudioApi;
using NAudio.Wave;
using PrivateType.Core.Dictation;

namespace PrivateType.App.Audio;

internal sealed class DefaultMicrophoneCapture : IAudioCapture
{
    // 100 ms of 16 kHz PCM16 mono, matching the frame size the recognizer and meter were tuned for.
    internal const int ChunkBytes = 3_200;
    private static readonly TimeSpan StopTimeout = TimeSpan.FromSeconds(2);
    private readonly string microphoneId;
    private readonly byte[] pending = new byte[ChunkBytes];
    private readonly TaskCompletionSource stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private MMDevice? device;
    private WasapiCapture? input;
    private int pendingBytes;
    private volatile bool stopping;

    public event Func<ReadOnlyMemory<byte>, ValueTask>? PcmAvailable;
    public event Action<Exception>? Faulted;

    public DefaultMicrophoneCapture(string microphoneId)
    {
        this.microphoneId = microphoneId;
    }

    // The device opens as recording starts, so a missing microphone fails the dictation's microphone step.
    public Task StartAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        device = MicrophoneCatalog.Open(microphoneId);
        // Shared mode with AUTOCONVERTPCM: Windows resamples the endpoint mix format to 16 kHz mono.
        input = new WasapiCapture(device, useEventSync: false, audioBufferMillisecondsLength: 100)
        {
            WaveFormat = new WaveFormat(16_000, 16, 1)
        };
        input.DataAvailable += OnDataAvailable;
        input.RecordingStopped += OnRecordingStopped;
        input.StartRecording();
        return Task.CompletedTask;
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        stopping = true;
        if (input is { CaptureState: not CaptureState.Stopped })
        {
            input.StopRecording();
            try
            {
                await stopped.Task.WaitAsync(StopTimeout, cancellationToken);
            }
            catch (TimeoutException)
            {
                // The capture thread may still be running, so the partial frame is not touched.
                return;
            }
        }
        await DeliverPartialFrameAsync(cancellationToken);
    }

    // The last words end in a frame shorter than 100 ms; deliver it rather than drop it, but never
    // let a stalled recognizer hold up the stop.
    private async Task DeliverPartialFrameAsync(CancellationToken cancellationToken)
    {
        if (pendingBytes == 0 || PcmAvailable is not { } deliver)
            return;

        var tail = pending.AsSpan(0, pendingBytes).ToArray();
        pendingBytes = 0;
        try
        {
            await deliver(tail).AsTask().WaitAsync(StopTimeout, cancellationToken);
        }
        catch (TimeoutException)
        {
        }
    }

    public ValueTask DisposeAsync()
    {
        if (input is not null)
        {
            input.DataAvailable -= OnDataAvailable;
            input.RecordingStopped -= OnRecordingStopped;
            input.Dispose();
        }
        device?.Dispose();
        return ValueTask.CompletedTask;
    }

    private void OnDataAvailable(object? sender, WaveInEventArgs e)
    {
        try
        {
            var offset = 0;
            while (offset < e.BytesRecorded)
            {
                var count = Math.Min(ChunkBytes - pendingBytes, e.BytesRecorded - offset);
                Buffer.BlockCopy(e.Buffer, offset, pending, pendingBytes, count);
                pendingBytes += count;
                offset += count;
                if (pendingBytes < ChunkBytes)
                    continue;

                pendingBytes = 0;
                PcmAvailable?.Invoke(pending.ToArray()).AsTask().GetAwaiter().GetResult();
            }
        }
        catch (Exception exception)
        {
            Faulted?.Invoke(exception);
            stopping = true;
            input?.StopRecording();
        }
    }

    private void OnRecordingStopped(object? sender, StoppedEventArgs e)
    {
        stopped.TrySetResult();
        if (e.Exception is not null && !stopping)
            Faulted?.Invoke(e.Exception);
    }
}
