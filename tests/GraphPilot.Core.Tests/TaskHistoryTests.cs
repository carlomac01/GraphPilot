// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

using GraphPilot.Core.Actions;
using GraphPilot.Core.Auth;
using GraphPilot.Core.Graph;
using GraphPilot.Core.Models;
using GraphPilot.Presentation.Services;
using GraphPilot.Presentation.ViewModels;
using Microsoft.Extensions.Logging.Abstractions;

namespace GraphPilot.Core.Tests;

public class TaskHistoryTests
{
    private static async Task<(Session Session, TempFolder Temp, FakeUi Ui, TaskHistory History, IReadOnlyList<ManagedDeviceInfo> Devices)> DemoAsync()
    {
        var temp = new TempFolder();
        var session = new Session(new MsalAuthService(Path.Combine(temp.Path, "auth"), NullLogger<MsalAuthService>.Instance), NullLoggerFactory.Instance);
        await session.UseDemoAsync();
        var devices = await session.Gateway!.ListManagedDevicesAsync(null, TestContext.Current.CancellationToken);
        return (session, temp, new FakeUi(), new TaskHistory(), devices);
    }

    /// <summary>Automatic checking is off so tests can step through checks themselves.</summary>
    private static ActionViewModel NewAction(Session session, FakeUi ui, TaskHistory history) =>
        new(session, ui, ui, ui, ui, new MemorySettings(), history, NullLogger<ActionViewModel>.Instance) { CheckAutomaticallyAfterRun = false };

    private static async Task<ActionViewModel> RunSyncAsync(Session session, FakeUi ui, TaskHistory history, IReadOnlyList<ManagedDeviceInfo> devices)
    {
        var vm = NewAction(session, ui, history);
        await vm.LoadAsync(BulkActionKind.Sync, devices);
        vm.IsConfirmed = true;
        await vm.RunCommand.ExecuteAsync(null);
        return vm;
    }

    private static ManagedDeviceInfo Online(IReadOnlyList<ManagedDeviceInfo> all) => all.First(d => d.LastSyncDateTime > DateTimeOffset.UtcNow.AddDays(-1));

    private static ManagedDeviceInfo Offline(IReadOnlyList<ManagedDeviceInfo> all) => all.First(d => d.LastSyncDateTime < DateTimeOffset.UtcNow - DemoIntuneGateway.OfflineAfter);

    [Fact]
    public async Task OnlyActionsThatRunAreAddedNewestFirst()
    {
        var (session, temp, ui, history, all) = await DemoAsync();
        using (temp)
        using (session)
        {
            var previewOnly = NewAction(session, ui, history);
            await previewOnly.LoadAsync(BulkActionKind.Sync, [Online(all)]);
            Assert.True(history.IsEmpty);

            var first = await RunSyncAsync(session, ui, history, [Online(all)]);
            var second = await RunSyncAsync(session, ui, history, [Offline(all)]);

            Assert.Equal([second, first], history.Tasks);
            Assert.Equal("2 task(s) this session", history.SummaryText);
            Assert.True(first.HasStarted);
            Assert.Equal("Sync devices · 1 device(s)", first.TaskTitle);
            Assert.Contains("Demo tenant", first.TaskDetailText, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task ProgressSegmentsFollowTheStatusCheck()
    {
        var (session, temp, ui, history, all) = await DemoAsync();
        using (temp)
        using (session)
        {
            var vm = await RunSyncAsync(session, ui, history, [Online(all), Offline(all)]);

            Assert.Equal((0d, 0d, 0d, 2d), (vm.ProgressConfirmed, vm.ProgressWaiting, vm.ProgressFailed, vm.ProgressPending));
            Assert.Contains("2 of 2 accepted by Intune · not checked", vm.ProgressLegend, StringComparison.Ordinal);
            Assert.Equal("Sent · not checked", vm.TaskStateText);

            vm.Delay = (_, ct) => Task.Delay(Timeout.Infinite, ct);
            await vm.CheckStatusCommand.ExecuteAsync(null);

            Assert.Equal((1d, 1d, 0d, 0d), (vm.ProgressConfirmed, vm.ProgressWaiting, vm.ProgressFailed, vm.ProgressPending));
            Assert.Contains("1 of 2 checked in (50%) · 1 waiting", vm.ProgressLegend, StringComparison.Ordinal);
            Assert.Equal("Checking automatically", vm.TaskStateText);

            vm.StopChecking();
            Assert.Equal("Waiting for devices", vm.TaskStateText);
            Assert.Equal(StatusSeverity.Success, vm.ProgressDoneSeverity);
        }
    }

    [Fact]
    public async Task FailedRequestsShowAsFailedSegmentsAndState()
    {
        var (session, temp, ui, history, all) = await DemoAsync();
        using (temp)
        using (session)
        {
            var failing = all.Single(d => d.SerialNumber == DemoIntuneGateway.FailingRenameSerial);
            var vm = NewAction(session, ui, history);
            await vm.LoadAsync(BulkActionKind.Rename, [failing]);
            vm.TemplateText = "KIOSK-{serial:-6}";
            vm.IsConfirmed = true;
            await vm.RunCommand.ExecuteAsync(null);

            Assert.Equal(1, vm.FailedRequests);
            Assert.Equal(1d, vm.ProgressFailed);
            Assert.Equal("Finished with problems", vm.TaskStateText);
            Assert.Contains("refused by Intune", vm.ProgressLegend, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task ActiveTasksAreCountedAndCannotBeClearedUntilFinished()
    {
        var (session, temp, ui, history, all) = await DemoAsync();
        using (temp)
        using (session)
        {
            var waiting = await RunSyncAsync(session, ui, history, [Offline(all)]);
            var done = await RunSyncAsync(session, ui, history, [Online(all)]);
            waiting.Delay = (_, ct) => Task.Delay(Timeout.Infinite, ct);

            waiting.AutoCheck = true;
            Assert.Equal(1, history.ActiveCount);
            Assert.Contains("1 active", history.SummaryText, StringComparison.Ordinal);

            history.ClearFinishedCommand.Execute(null);
            Assert.Equal([waiting], history.Tasks);

            Assert.True(history.Remove(waiting));
            Assert.False(waiting.AutoCheck);
            Assert.True(history.IsEmpty);
            Assert.Equal(0, history.ActiveCount);
            _ = done;
        }
    }

    [Fact]
    public async Task ChecksOnlyRunAgainstTheTenantTheTaskRanIn()
    {
        var (session, temp, ui, history, all) = await DemoAsync();
        using (temp)
        using (session)
        {
            var vm = await RunSyncAsync(session, ui, history, [Online(all)]);
            Assert.True(vm.CanCheckStatus);

            await session.DisconnectAsync();

            Assert.False(vm.IsSameTenant);
            Assert.False(vm.CheckStatusCommand.CanExecute(null));
            Assert.True(await vm.CheckOnceAsync(TestContext.Current.CancellationToken));
            Assert.Contains("Connect to it again", vm.CheckErrorText, StringComparison.Ordinal);

            await session.UseDemoAsync();
            Assert.True(vm.CanCheckStatus);
        }
    }

    [Fact]
    public async Task OpenReopensTheSameTaskAndLeavingIsAllowedWhileRunning()
    {
        var (session, temp, ui, history, all) = await DemoAsync();
        using (temp)
        using (session)
        {
            var vm = await RunSyncAsync(session, ui, history, [Online(all)]);

            vm.OpenTaskCommand.Execute(null);
            Assert.Contains("task:Sync", ui.Calls);
            Assert.True(vm.GoBackCommand.CanExecute(null));
        }
    }

    [Fact]
    public void CheckInWithinTheClockAllowanceSaysSoHonestly()
    {
        var requested = new DateTimeOffset(2026, 12, 3, 5, 37, 0, TimeSpan.Zero);
        var status = new DeviceStatus("00000000-0000-0000-0000-000000000001", "iPad", requested.AddSeconds(-40), null, []);

        var result = ActionVerifier.Evaluate(BulkActionKind.Sync, string.Empty, requested, status, requested.AddMinutes(1), TimeZoneInfo.Utc, System.Globalization.CultureInfo.GetCultureInfo("en-AU"));

        Assert.Equal(VerifyState.Confirmed, result.State);
        Assert.Contains("within a minute of the request", result.Detail, StringComparison.Ordinal);
        Assert.DoesNotContain("right after", result.Detail, StringComparison.Ordinal);
    }
}
