using ParakeetRuntime.Net.Testing;
using Xunit;
using PrivateType.App.Settings;
using PrivateType.App.Speech;
using PrivateType.Core.Dictation;
using PrivateType.Core.Settings;

namespace PrivateType.App.Tests.Speech;

public sealed class ModelInMemoryTests : IDisposable
{
    private readonly string modelPath = Path.Combine(Directory.CreateTempSubdirectory("privatetype-memory-").FullName, "model.bin");
    private readonly FakeSpeechModel package = new() { HasGpu = true, GpuName = "NVIDIA GeForce MX450" };
    private readonly ParakeetEngine engine;
    private readonly DictationSessionCoordinator sessions = new(() => throw new InvalidOperationException("No dictation starts here."));
    private readonly List<string> statuses = [];
    private readonly List<Exception> standbyFailures = [];
    private readonly ModelInMemory model;
    private PortableSettings settings = PortableSettings.Default with { ModelIdleTimeoutMinutes = 10, ModelDevice = ModelDevices.Processor };
    private Func<Task> duringWait = () => Task.CompletedTask;
    private bool held;
    private int waits;

    public ModelInMemoryTests()
    {
        File.WriteAllBytes(modelPath, []);
        engine = new ParakeetEngine((_, _, _) => { }, _ => package);
        model = new ModelInMemory(engine, sessions, () => settings, () => held, (_, _, _) => { }, _ =>
        {
            waits++;
            return duringWait();
        });
        model.StatusChanged += statuses.Add;
        model.StandbyFailed += standbyFailures.Add;
    }

    public void Dispose()
    {
        model.Dispose();
        engine.Dispose();
        Directory.Delete(Path.GetDirectoryName(modelPath)!, recursive: true);
    }

    [Fact]
    public async Task Startup_loads_the_model_so_the_first_dictation_does_not_wait()
    {
        model.UseFile(modelPath);

        await model.LoadInStandbyAsync();

        Assert.True(model.IsLoaded);
        Assert.Equal(["Loading local model", "Dictation ready"], statuses);
    }

    [Fact]
    public async Task Startup_leaves_the_model_out_of_memory_when_it_is_unloaded_after_each_dictation()
    {
        settings = settings with { ModelIdleTimeoutMinutes = ModelIdleTimeouts.EachDictation };
        model.UseFile(modelPath);

        await model.LoadInStandbyAsync();

        Assert.False(model.IsLoaded);
        Assert.Equal([ModelInMemory.LoadsWithEachDictationStatus], statuses);
    }

    // Right after sign-in the disk is busy, so a first load can miss its deadline.
    [Fact]
    public async Task A_failed_startup_load_is_tried_again()
    {
        model.UseFile(modelPath);
        File.Delete(modelPath);
        duringWait = () => File.WriteAllBytesAsync(modelPath, []);

        await model.LoadInStandbyAsync();

        Assert.True(model.IsLoaded);
        Assert.Equal(1, waits);
        Assert.Empty(standbyFailures);
    }

    [Fact]
    public async Task Startup_gives_up_after_three_failures_and_says_so_once()
    {
        model.UseFile(modelPath);
        File.Delete(modelPath);

        await model.LoadInStandbyAsync();

        Assert.IsType<FileNotFoundException>(Assert.Single(standbyFailures));
        Assert.Equal(ModelInMemory.StandbyAttempts - 1, waits);
        Assert.Equal("Model could not load", statuses[^1]);
    }

    [Fact]
    public async Task Startup_stops_trying_once_a_dictation_loads_the_model_itself()
    {
        model.UseFile(modelPath);
        File.Delete(modelPath);
        duringWait = () => { held = true; return Task.CompletedTask; };

        await model.LoadInStandbyAsync();

        Assert.Equal(1, waits);
        Assert.Empty(standbyFailures);
    }

    [Fact]
    public async Task Choosing_another_device_loads_the_model_again()
    {
        model.UseFile(modelPath);
        await model.EnsureLoadedAsync();
        settings = settings with { ModelDevice = ModelDevices.Automatic };
        Assert.False(model.IsLoaded);
        // The old engine still transcribes, so a new dictation must wait rather than listen at once.
        Assert.False(model.CanListenWhileLoading);

        await model.EnsureLoadedAsync();

        Assert.True(model.IsLoaded);
        Assert.True(engine.IsUsingGpu);
    }

    [Fact]
    public async Task The_model_leaves_memory_after_a_dictation_when_asked_to()
    {
        settings = settings with { ModelIdleTimeoutMinutes = ModelIdleTimeouts.EachDictation };
        model.UseFile(modelPath);
        await model.EnsureLoadedAsync();
        var redrawn = 0;
        model.Changed += () => redrawn++;

        model.ScheduleUnload();
        await sessions.WhenIdleAsync();

        Assert.False(engine.IsReady);
        Assert.Equal(1, redrawn);
        Assert.Equal(ModelInMemory.LoadsWithEachDictationStatus, statuses[^1]);
    }

    [Fact]
    public async Task An_idle_model_is_unloaded_after_the_time_chosen_last()
    {
        model.UseFile(modelPath);
        await model.EnsureLoadedAsync();

        foreach (var minutes in IdleTimeoutOption.Supported.Select(option => option.Minutes).Where(minutes => minutes > 0))
        {
            settings = settings with { ModelIdleTimeoutMinutes = minutes };
            model.ScheduleUnload();
            Assert.Equal(TimeSpan.FromMinutes(minutes), model.IdleUnloadIn);
        }
    }

    [Fact]
    public async Task A_new_dictation_and_a_changed_choice_both_call_off_the_waiting_unload()
    {
        model.UseFile(modelPath);
        await model.EnsureLoadedAsync();
        model.ScheduleUnload();

        model.KeepLoaded();
        Assert.Null(model.IdleUnloadIn);

        model.ScheduleUnload();
        settings = settings with { ModelIdleTimeoutMinutes = ModelIdleTimeouts.EachDictation };
        model.ScheduleUnload();
        Assert.Null(model.IdleUnloadIn);
    }

    [Fact]
    public async Task The_model_stays_while_the_shortcut_is_held()
    {
        settings = settings with { ModelIdleTimeoutMinutes = ModelIdleTimeouts.EachDictation };
        model.UseFile(modelPath);
        await model.EnsureLoadedAsync();
        held = true;

        model.ScheduleUnload();

        Assert.True(engine.IsReady);
    }

    [Fact]
    public async Task A_recording_made_while_the_model_loaded_says_when_that_load_failed()
    {
        var transcribe = model.TranscribeAfter(Task.FromException(new TimeoutException()));

        var failure = await Assert.ThrowsAsync<InvalidOperationException>(() => transcribe([], CancellationToken.None));

        Assert.IsType<TimeoutException>(failure.InnerException);
    }

    [Theory]
    [InlineData(true, true, "Dictation ready")]
    [InlineData(true, false, "Dictation ready")]
    [InlineData(false, true, "Dictation ready — model loads with each dictation")]
    [InlineData(false, false, "Dictation ready — model unloaded")]
    public void The_resting_status_says_whether_the_model_is_loaded(bool loaded, bool unloadsAfterEachDictation, string status) =>
        Assert.Equal(status, ModelInMemory.RestingStatusFor(loaded, unloadsAfterEachDictation));
}
