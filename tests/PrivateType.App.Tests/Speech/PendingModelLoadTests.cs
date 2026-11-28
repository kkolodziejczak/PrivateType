using Xunit;
using PrivateType.App.Speech;

namespace PrivateType.App.Tests.Speech;

public sealed class PendingModelLoadTests
{
    [Fact]
    public async Task Second_request_waits_for_the_load_already_in_progress()
    {
        var ready = false;
        var loadCount = 0;
        var readiness = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var loads = new PendingModelLoad(
            async () =>
            {
                loadCount++;
                await readiness.Task;
                ready = true;
            },
            () => ready);

        var firstRequest = loads.EnsureLoadedAsync();
        Assert.False(loads.IsLoaded);

        var secondRequest = loads.EnsureLoadedAsync();

        Assert.Equal(1, loadCount);
        Assert.False(firstRequest.IsCompleted);
        Assert.False(secondRequest.IsCompleted);

        readiness.SetResult();
        await Task.WhenAll(firstRequest, secondRequest).WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(1, loadCount);
        Assert.True(loads.IsLoaded);
    }

    [Fact]
    public async Task Failed_model_load_can_be_retried()
    {
        var ready = false;
        var loadCount = 0;
        var loads = new PendingModelLoad(
            () =>
            {
                loadCount++;
                if (loadCount == 1)
                    return Task.FromException(new TimeoutException("model readiness timed out"));

                ready = true;
                return Task.CompletedTask;
            },
            () => ready);

        await Assert.ThrowsAsync<TimeoutException>(() => loads.EnsureLoadedAsync());
        Assert.False(loads.IsLoaded);

        await loads.EnsureLoadedAsync();

        Assert.Equal(2, loadCount);
        Assert.True(loads.IsLoaded);
    }
}
