// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Net;
using GraphPilot.Core.Actions;
using GraphPilot.Core.Auth;
using GraphPilot.Core.Graph;
using GraphPilot.Core.Models;
using GraphPilot.Presentation.Services;
using GraphPilot.Presentation.ViewModels;
using Microsoft.Extensions.Logging.Abstractions;

namespace GraphPilot.Core.Tests;

public class ActionVerifierTests
{
    private static readonly DateTimeOffset Requested = new(2026, 12, 2, 22, 50, 0, TimeSpan.Zero);
    private static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("en-AU");

    private static DeviceStatus Status(DateTimeOffset? lastSync, string name = "PC-1", string? category = null, params DeviceActionStatus[] actions) =>
        new("00000000-0000-0000-0000-000000000001", name, lastSync, category, actions);

    private static VerifyResult Sync(DeviceStatus status, TimeSpan waited) =>
        ActionVerifier.Evaluate(BulkActionKind.Sync, string.Empty, Requested, status, Requested + waited, TimeZoneInfo.Utc, Culture);

    [Fact]
    public void SyncIsConfirmedWhenTheDeviceCheckedInAfterTheRequest()
    {
        var result = Sync(Status(Requested.AddMinutes(8)), TimeSpan.FromMinutes(10));

        Assert.Equal(VerifyState.Confirmed, result.State);
        Assert.Equal("Checked in", result.Summary);
        Assert.Contains("8 min after the request", result.Detail, StringComparison.Ordinal);
        Assert.Contains("10:58", result.Detail, StringComparison.Ordinal);
        Assert.True(result.IsFinal);
    }

    [Fact]
    public void SmallClockDifferencesStillCountAsCheckedIn() =>
        Assert.Equal(VerifyState.Confirmed, Sync(Status(Requested.AddSeconds(-30)), TimeSpan.FromMinutes(1)).State);

    [Theory]
    [InlineData(2, "within a few minutes")]
    [InlineData(10, "asleep, locked or offline")]
    [InlineData(45, "probably offline")]
    public void WaitingSyncExplainsWhatToExpect(int minutesWaited, string expected)
    {
        var result = Sync(Status(Requested.AddHours(-3)), TimeSpan.FromMinutes(minutesWaited));

        Assert.Equal(VerifyState.Waiting, result.State);
        Assert.Contains("before the request", result.Detail, StringComparison.Ordinal);
        Assert.Contains(expected, result.Detail, StringComparison.Ordinal);
        Assert.False(result.IsFinal);
    }

    [Fact]
    public void SyncShowsIntuneActionStatusAndFailures()
    {
        var pending = Sync(Status(Requested.AddDays(-2), actions: new DeviceActionStatus("syncDevice", "pending", Requested, Requested)), TimeSpan.FromMinutes(3));
        Assert.Equal(VerifyState.Waiting, pending.State);
        Assert.Contains("Intune device action status: pending", pending.Detail, StringComparison.Ordinal);

        var unsupported = Sync(Status(Requested.AddDays(-2), actions: new DeviceActionStatus("syncDevice", "notSupported", Requested, Requested)), TimeSpan.FromMinutes(3));
        Assert.Equal(VerifyState.Failed, unsupported.State);
        Assert.Contains("not supported", unsupported.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void SyncWithoutAnyCheckInSaysSo() =>
        Assert.Contains("no check-in time", Sync(Status(null), TimeSpan.FromMinutes(1)).Detail, StringComparison.Ordinal);

    [Fact]
    public void RenameIsConfirmedWhenIntuneShowsTheNewName()
    {
        var result = ActionVerifier.Evaluate(BulkActionKind.Rename, "LT-25ABC", Requested, Status(Requested.AddMinutes(5), "lt-25abc"), Requested.AddMinutes(6), TimeZoneInfo.Utc, Culture);
        Assert.Equal(VerifyState.Confirmed, result.State);
        Assert.Equal("Renamed", result.Summary);
    }

    [Fact]
    public void RenameWaitingExplainsCheckInAndRestart()
    {
        var notYet = ActionVerifier.Evaluate(BulkActionKind.Rename, "NEW", Requested, Status(Requested.AddHours(-1), "OLD"), Requested.AddMinutes(5), TimeZoneInfo.Utc, Culture);
        Assert.Equal(VerifyState.Waiting, notYet.State);
        Assert.Contains("hasn't checked in since the request", notYet.Detail, StringComparison.Ordinal);

        var checkedIn = ActionVerifier.Evaluate(BulkActionKind.Rename, "NEW", Requested, Status(Requested.AddMinutes(2), "OLD"), Requested.AddMinutes(5), TimeZoneInfo.Utc, Culture);
        Assert.Contains("restart", checkedIn.Detail, StringComparison.Ordinal);

        var failed = ActionVerifier.Evaluate(BulkActionKind.Rename, "NEW", Requested,
            Status(Requested, "OLD", actions: new DeviceActionStatus("setDeviceName", "failed", Requested, Requested)), Requested.AddMinutes(5), TimeZoneInfo.Utc, Culture);
        Assert.Equal(VerifyState.Failed, failed.State);
    }

    [Fact]
    public void CategoryIsConfirmedOrStillShowsTheOldOne()
    {
        Assert.Equal(VerifyState.Confirmed,
            ActionVerifier.Evaluate(BulkActionKind.SetCategory, "Spare devices", Requested, Status(null, category: "Spare devices"), Requested, TimeZoneInfo.Utc, Culture).State);

        var waiting = ActionVerifier.Evaluate(BulkActionKind.SetCategory, "Spare devices", Requested, Status(null), Requested, TimeZoneInfo.Utc, Culture);
        Assert.Equal(VerifyState.Waiting, waiting.State);
        Assert.Contains("no category", waiting.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void OtherDaysIncludeTheDate()
    {
        var result = Sync(Status(Requested.AddDays(-3)), TimeSpan.FromMinutes(1));
        Assert.Contains("29 Nov", result.Detail, StringComparison.Ordinal);
    }
}

public class DeviceStatusGatewayTests
{
    private static (GraphIntuneGateway Gateway, FakeHandler Handler, List<IReadOnlyList<string>> Scopes) Create()
    {
        var handler = new FakeHandler();
        var scopes = new List<IReadOnlyList<string>>();
        var client = new GraphHttpClient(new HttpClient(handler), (s, _) => { scopes.Add(s); return Task.FromResult("t"); }, NullLogger.Instance, (_, _) => Task.CompletedTask);
        return (new GraphIntuneGateway(client), handler, scopes);
    }

    [Fact]
    public async Task ReadsStatusAndActionResultsWithReadScope()
    {
        var (gateway, handler, scopes) = Create();
        var id = Guid.NewGuid().ToString();
        handler.Enqueue(HttpStatusCode.OK, $$"""
            {"id":"{{id}}","deviceName":"iPad","lastSyncDateTime":"2026-12-02T11:58:00Z","deviceCategoryDisplayName":"Shared iPads",
             "deviceActionResults":[{"actionName":"syncDevice","actionState":"pending","startDateTime":"2026-12-02T11:50:00Z","lastUpdatedDateTime":"2026-12-02T11:51:00Z"}]}
            """);

        var status = await gateway.GetDeviceStatusAsync(id, TestContext.Current.CancellationToken);

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Contains($"/v1.0/deviceManagement/managedDevices/{id}?$select=", request.Uri.ToString(), StringComparison.Ordinal);
        Assert.Contains("deviceActionResults", request.Uri.ToString(), StringComparison.Ordinal);
        Assert.Equal(GraphScopes.Read, scopes.Single());
        Assert.Equal(new DateTimeOffset(2026, 12, 2, 11, 58, 0, TimeSpan.Zero), status.LastSyncDateTime);
        var action = Assert.Single(status.ActionResults);
        Assert.Equal(("syncDevice", "pending"), (action.ActionName, action.ActionState));
    }

    [Fact]
    public async Task FallsBackWithoutActionResultsIfGraphRejectsThem()
    {
        var (gateway, handler, _) = Create();
        handler.Enqueue(HttpStatusCode.BadRequest, """{"error":{"code":"BadRequest","message":"Invalid select"}}""")
               .Enqueue(HttpStatusCode.OK, """{"id":"x","deviceName":"PC","lastSyncDateTime":"2026-12-02T11:58:00Z"}""");

        var status = await gateway.GetDeviceStatusAsync(Guid.NewGuid().ToString(), TestContext.Current.CancellationToken);

        Assert.Equal(2, handler.Requests.Count);
        Assert.DoesNotContain("deviceActionResults", handler.Requests[1].Uri.ToString(), StringComparison.Ordinal);
        Assert.Empty(status.ActionResults);
        Assert.Equal("PC", status.DeviceName);
    }

    [Fact]
    public async Task RejectsNonGuidIds()
    {
        var (gateway, handler, _) = Create();
        await Assert.ThrowsAnyAsync<ArgumentException>(() => gateway.GetDeviceStatusAsync("../../me", TestContext.Current.CancellationToken));
        Assert.Empty(handler.Requests);
    }
}

public class DemoStatusTests
{
    [Fact]
    public async Task OnlineDevicesCheckInAndOfflineOnesStayPending()
    {
        var ct = TestContext.Current.CancellationToken;
        var demo = new DemoIntuneGateway(delay: (_, _) => Task.CompletedTask);
        var devices = await demo.ListManagedDevicesAsync(null, ct);
        var online = devices.First(d => d.LastSyncDateTime > DateTimeOffset.UtcNow.AddDays(-1));
        var offline = devices.First(d => d.LastSyncDateTime < DateTimeOffset.UtcNow - DemoIntuneGateway.OfflineAfter);
        var before = DateTimeOffset.UtcNow;

        await demo.SyncDeviceAsync(online.Id, ct);
        await demo.SyncDeviceAsync(offline.Id, ct);

        var onlineStatus = await demo.GetDeviceStatusAsync(online.Id, ct);
        Assert.True(onlineStatus.LastSyncDateTime >= before);
        Assert.Equal("done", Assert.Single(onlineStatus.ActionResults).ActionState);

        var offlineStatus = await demo.GetDeviceStatusAsync(offline.Id, ct);
        Assert.Equal(offline.LastSyncDateTime, offlineStatus.LastSyncDateTime);
        Assert.Equal("pending", Assert.Single(offlineStatus.ActionResults).ActionState);

        await Assert.ThrowsAsync<GraphRequestException>(() => demo.GetDeviceStatusAsync(Guid.NewGuid().ToString(), ct));
    }
}

public class StatusCheckViewModelTests
{
    private static async Task<(Session Session, TempFolder Temp, FakeUi Ui, IReadOnlyList<ManagedDeviceInfo> Devices)> DemoAsync()
    {
        var temp = new TempFolder();
        var session = new Session(new MsalAuthService(Path.Combine(temp.Path, "auth"), NullLogger<MsalAuthService>.Instance), NullLoggerFactory.Instance);
        await session.UseDemoAsync();
        var devices = await session.Gateway!.ListManagedDevicesAsync(null, TestContext.Current.CancellationToken);
        return (session, temp, new FakeUi(), devices);
    }

    /// <summary>Runs an action. Automatic checking is off unless asked for, so tests can step through checks themselves.</summary>
    private static async Task<ActionViewModel> RunAsync(Session session, FakeUi ui, BulkActionKind kind, IReadOnlyList<ManagedDeviceInfo> devices, Action<ActionViewModel>? configure = null, bool automatic = false)
    {
        var vm = new ActionViewModel(session, ui, ui, ui, ui, new MemorySettings(), new TaskHistory(), NullLogger<ActionViewModel>.Instance)
        {
            CheckAutomaticallyAfterRun = automatic,
        };
        await vm.LoadAsync(kind, devices);
        configure?.Invoke(vm);
        vm.IsConfirmed = true;
        await vm.RunCommand.ExecuteAsync(null);
        return vm;
    }

    [Fact]
    public async Task SyncCheckShowsWhichDevicesCheckedInAndWhichAreWaiting()
    {
        var (session, temp, ui, all) = await DemoAsync();
        using (temp)
        using (session)
        {
            var online = all.First(d => d.LastSyncDateTime > DateTimeOffset.UtcNow.AddDays(-1));
            var offline = all.First(d => d.LastSyncDateTime < DateTimeOffset.UtcNow - DemoIntuneGateway.OfflineAfter);
            var vm = await RunAsync(session, ui, BulkActionKind.Sync, [online, offline]);

            Assert.True(vm.HasVerifiable);
            Assert.All(vm.ResultRows, r => Assert.Equal("Not checked yet", r.StatusNowText));
            Assert.True(vm.CheckStatusCommand.CanExecute(null));

            await vm.CheckStatusCommand.ExecuteAsync(null);

            var onlineRow = vm.ResultRows.Single(r => r.Result.Device.Id == online.Id);
            var offlineRow = vm.ResultRows.Single(r => r.Result.Device.Id == offline.Id);
            Assert.Equal(VerifyState.Confirmed, onlineRow.Verification!.State);
            Assert.Equal(StatusSeverity.Success, onlineRow.StatusNowSeverity);
            Assert.Equal(VerifyState.Waiting, offlineRow.Verification!.State);
            Assert.Contains("pending", offlineRow.StatusNowDetail, StringComparison.Ordinal);
            Assert.Contains("1 checked in · 1 waiting", vm.CheckSummary, StringComparison.Ordinal);

            vm.ShowOnlyUnconfirmed = true;
            Assert.Equal(offline.Id, Assert.Single(vm.ResultRows).Result.Device.Id);
            vm.ShowOnlyUnconfirmed = false;
            Assert.Equal(2, vm.ResultRows.Count);
        }
    }

    [Fact]
    public async Task AutomaticCheckingStopsAfterThirtyMinutes()
    {
        var (session, temp, ui, all) = await DemoAsync();
        using (temp)
        using (session)
        {
            var offline = all.First(d => d.LastSyncDateTime < DateTimeOffset.UtcNow - DemoIntuneGateway.OfflineAfter);
            var vm = await RunAsync(session, ui, BulkActionKind.Sync, [offline]);
            var now = DateTimeOffset.UtcNow;
            var checks = 0;
            vm.Clock = () => now;
            vm.Delay = (interval, _) => { now += interval; checks++; return Task.CompletedTask; };

            vm.AutoCheck = true;
            var deadline = DateTime.UtcNow.AddSeconds(20);
            while (vm.AutoCheck && DateTime.UtcNow < deadline)
            {
                await Task.Delay(50, TestContext.Current.CancellationToken);
            }

            Assert.False(vm.AutoCheck);
            Assert.Equal(30, checks);
            Assert.Contains("after 30 minutes", vm.AutoCheckNote, StringComparison.Ordinal);
            Assert.Equal(VerifyState.Waiting, vm.ResultRows.Single().Verification!.State);
            Assert.Contains("probably offline", vm.ResultRows.Single().StatusNowDetail, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task CheckingStartsByItselfAfterARunAndStopsWhenEveryDeviceIsConfirmed()
    {
        var (session, temp, ui, all) = await DemoAsync();
        using (temp)
        using (session)
        {
            var online = all.Where(d => d.LastSyncDateTime > DateTimeOffset.UtcNow.AddDays(-1)).Take(3).ToList();
            var vm = await RunAsync(session, ui, BulkActionKind.Sync, online, automatic: true);

            var deadline = DateTime.UtcNow.AddSeconds(20);
            while (vm.AutoCheck && DateTime.UtcNow < deadline)
            {
                await Task.Delay(50, TestContext.Current.CancellationToken);
            }

            Assert.All(vm.ResultRows, r => Assert.Equal(VerifyState.Confirmed, r.Verification!.State));
            Assert.Contains("all 3 device(s) checked in", vm.CheckSummary, StringComparison.Ordinal);
            Assert.Contains("final status", vm.AutoCheckNote, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task CheckStatusKeepsCheckingAutomaticallyWhileDevicesAreWaiting()
    {
        var (session, temp, ui, all) = await DemoAsync();
        using (temp)
        using (session)
        {
            var offline = all.First(d => d.LastSyncDateTime < DateTimeOffset.UtcNow - DemoIntuneGateway.OfflineAfter);
            var vm = await RunAsync(session, ui, BulkActionKind.Sync, [offline]);
            vm.Delay = (_, ct) => Task.Delay(Timeout.Infinite, ct);

            await vm.CheckStatusCommand.ExecuteAsync(null);

            Assert.Equal(VerifyState.Waiting, vm.ResultRows.Single().Verification!.State);
            Assert.True(vm.AutoCheck);
            Assert.Contains("Checking automatically", vm.AutoCheckNote, StringComparison.Ordinal);
            Assert.Contains("can't make a device sync sooner", vm.CheckIntervalExplanation, StringComparison.Ordinal);

            vm.StopChecking();
            Assert.False(vm.AutoCheck);
        }
    }

    [Fact]
    public async Task RenameAndCategoryChecksConfirmTheNewValues()
    {
        var (session, temp, ui, all) = await DemoAsync();
        using (temp)
        using (session)
        {
            var windows = all.Where(d => d.Platform == DevicePlatform.Windows && d.SerialNumber != DemoIntuneGateway.FailingRenameSerial).Take(2).ToList();
            var rename = await RunAsync(session, ui, BulkActionKind.Rename, windows, vm => vm.TemplateText = "KIOSK-{serial:-6}");
            await rename.CheckStatusCommand.ExecuteAsync(null);
            Assert.All(rename.ResultRows, r => Assert.Equal("Renamed", r.StatusNowText));
            Assert.Contains("all 2 device(s) renamed", rename.CheckSummary, StringComparison.Ordinal);

            var category = await RunAsync(session, ui, BulkActionKind.SetCategory, windows, vm => vm.SelectedCategoryIndex = vm.Categories.ToList().FindIndex(c => c.DisplayName == "Spare devices"));
            await category.CheckStatusCommand.ExecuteAsync(null);
            Assert.All(category.ResultRows, r => Assert.Equal(VerifyState.Confirmed, r.Verification!.State));
        }
    }

    [Fact]
    public async Task FailedRequestsAreNotCheckedAndExportIncludesStatus()
    {
        var (session, temp, ui, all) = await DemoAsync();
        using (temp)
        using (session)
        {
            var failing = all.Single(d => d.SerialNumber == DemoIntuneGateway.FailingRenameSerial);
            var ok = all.First(d => d.Platform == DevicePlatform.Windows && d.Id != failing.Id);
            var vm = await RunAsync(session, ui, BulkActionKind.Rename, [failing, ok], v => v.TemplateText = "KIOSK-{serial:-6}");

            await vm.CheckStatusCommand.ExecuteAsync(null);

            var failedRow = vm.ResultRows.Single(r => r.Result.Device.Id == failing.Id);
            Assert.False(failedRow.CanVerify);
            Assert.Null(failedRow.Verification);
            Assert.Equal("Not applicable", failedRow.StatusNowText);

            ui.SavePath = Path.Combine(temp.Path, "results.csv");
            await vm.ExportResultsCommand.ExecuteAsync(null);
            var csv = await File.ReadAllTextAsync(ui.SavePath, TestContext.Current.CancellationToken);
            Assert.Contains("Status now", csv, StringComparison.Ordinal);
            Assert.Contains("Renamed", csv, StringComparison.Ordinal);
            Assert.Contains("Requested at (UTC)", csv, StringComparison.Ordinal);
        }
    }
}
