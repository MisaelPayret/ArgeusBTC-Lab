using System.Windows.Threading;
using ArgeusBTC.Core.Safety;
using ArgeusBTC.Desktop.Services;
using ArgeusBTC.Desktop.ViewModels;

namespace ArgeusBTC.Desktop.Tests;

public class DashboardTemperatureTests
{
    [Fact]
    public Task Automatically_refreshes_temperature_with_no_mining_session() => OnDispatcher(async () =>
    {
        var updates = 0;
        var refreshedTwice = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var dashboard = new DashboardViewModel(new AppState(), () => new TemperatureObservation(
            new TemperatureReading(50 + Interlocked.Increment(ref updates), DateTimeOffset.UtcNow, "HWiNFO · CPU"),
            "Solo consulta"));
        dashboard.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(DashboardViewModel.Temperature) && dashboard.Temperature >= 52)
            {
                refreshedTwice.TrySetResult();
            }
        };

        await refreshedTwice.Task.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.False(dashboard.IsRunning);
        Assert.True(dashboard.TempHistory.Count >= 2);
        Assert.True(dashboard.Temperature >= 52);
    });

    [Fact]
    public Task Displays_a_real_reading_while_stopped_without_arming_the_safety_gate() => OnDispatcher(async () =>
    {
        var app = new AppState();
        using var dashboard = new DashboardViewModel(app, () => new TemperatureObservation(
            new TemperatureReading(57.3, DateTimeOffset.UtcNow, "HWiNFO · CPU (Tctl/Tdie)"), "Solo consulta"));

        await dashboard.UpdateTemperatureAsync();
        dashboard.Consent = true;

        Assert.False(dashboard.IsRunning);
        Assert.Equal(57.3, dashboard.Temperature);
        Assert.Single(dashboard.TempHistory);
        Assert.Contains("HWiNFO", dashboard.TemperatureSource);
        Assert.Equal(GateStatus.Unknown, dashboard.Gates.Single(g => g.Id == "sensor").Status);
        Assert.False(dashboard.CanStart);
    });

    [Fact]
    public Task Discards_the_display_and_history_when_the_source_disappears() => OnDispatcher(async () =>
    {
        var observations = new Queue<TemperatureObservation>(
        [
            new(new TemperatureReading(55, DateTimeOffset.UtcNow, "HWiNFO · CPU"), "Solo consulta"),
            new(null, "Memoria compartida no disponible"),
        ]);
        using var dashboard = new DashboardViewModel(new AppState(), observations.Dequeue);

        await dashboard.UpdateTemperatureAsync();
        await dashboard.UpdateTemperatureAsync();

        Assert.Null(dashboard.Temperature);
        Assert.Empty(dashboard.TempHistory);
        Assert.Contains("no disponible", dashboard.TemperatureStatus);
    });

    [Fact]
    public Task Rejects_a_sample_that_became_stale_before_the_ui_received_it() => OnDispatcher(async () =>
    {
        using var dashboard = new DashboardViewModel(new AppState(), () => new TemperatureObservation(
            new TemperatureReading(55, DateTimeOffset.UtcNow.AddSeconds(-6), "HWiNFO · CPU"), "Solo consulta"));

        await dashboard.UpdateTemperatureAsync();

        Assert.Null(dashboard.Temperature);
        Assert.Contains("dejó de actualizar", dashboard.TemperatureStatus);
    });

    [Fact]
    public Task Expires_the_display_if_a_subsequent_read_gets_stuck() => OnDispatcher(async () =>
    {
        var reads = 0;
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var release = new ManualResetEventSlim();
        using var dashboard = new DashboardViewModel(new AppState(), () =>
        {
            if (Interlocked.Increment(ref reads) == 1)
            {
                return new(new TemperatureReading(55, DateTimeOffset.UtcNow.AddSeconds(-4), "HWiNFO · CPU"), "Solo consulta");
            }

            started.TrySetResult();
            release.Wait();
            return new(null, "Memoria compartida no disponible");
        });

        Task? pending = null;
        try
        {
            await dashboard.UpdateTemperatureAsync();
            Assert.Equal(55, dashboard.Temperature);
            pending = dashboard.UpdateTemperatureAsync();
            await started.Task.WaitAsync(TimeSpan.FromSeconds(4));

            var expired = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            dashboard.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(DashboardViewModel.Temperature) && dashboard.Temperature is null)
                {
                    expired.TrySetResult();
                }
            };
            await expired.Task.WaitAsync(TimeSpan.FromSeconds(4));

            Assert.Null(dashboard.Temperature);
            Assert.Empty(dashboard.TempHistory);
        }
        finally
        {
            release.Set();
            if (pending is not null)
            {
                await pending;
            }
        }
    });

    [Fact]
    public Task Ignores_a_real_reading_that_arrives_after_simulation_was_enabled() => OnDispatcher(async () =>
    {
        var app = new AppState();
        using var release = new ManualResetEventSlim();
        using var dashboard = new DashboardViewModel(app, () =>
        {
            release.Wait();
            return new(new TemperatureReading(55, DateTimeOffset.UtcNow, "HWiNFO · CPU"), "Solo consulta");
        });

        var update = dashboard.UpdateTemperatureAsync();
        Assert.False(update.IsCompleted);
        app.IsDemo = true;
        release.Set();
        await update;

        Assert.Null(dashboard.Temperature);
        Assert.Equal("Lectura simulada", dashboard.TemperatureSource);
        Assert.Empty(dashboard.TempHistory);
    });

    private static async Task OnDispatcher(Func<Task> test)
    {
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            var dispatcher = Dispatcher.CurrentDispatcher;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
            dispatcher.BeginInvoke(async () =>
            {
                try
                {
                    await test();
                    completed.SetResult();
                }
                catch (Exception error)
                {
                    completed.SetException(error);
                }
                finally
                {
                    dispatcher.BeginInvokeShutdown(DispatcherPriority.Background);
                }
            });
            Dispatcher.Run();
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        await completed.Task.WaitAsync(TimeSpan.FromSeconds(10));
        thread.Join();
    }
}
