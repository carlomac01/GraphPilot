// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

using System.Net;
using GraphPilot.Core.Actions;
using GraphPilot.Core.Auth;
using GraphPilot.Core.Diagnostics;
using GraphPilot.Core.Export;
using GraphPilot.Core.Graph;
using GraphPilot.Core.Models;
using GraphPilot.Core.Querying;
using Microsoft.Extensions.Logging.Abstractions;

namespace GraphPilot.Core.Tests;

public class BulkExecutorTests
{
    private static DemoIntuneGateway Demo() => new(seed: 7, delay: (_, _) => Task.CompletedTask);

    [Fact]
    public async Task RenamesDemoDevicesAndReportsPerDeviceFailure()
    {
        var gateway = Demo();
        var devices = await gateway.ListManagedDevicesAsync(null, TestContext.Current.CancellationToken);
        var targets = devices.Where(d => d.Platform == DevicePlatform.Windows).Take(5)
            .Append(devices.Single(d => d.SerialNumber == DemoIntuneGateway.FailingRenameSerial)).ToList();
        var template = TestDevices.Template("PC-{serial}");
        var plan = ActionPlanner.PlanRenameFromTemplate(targets, template);
        var progress = new List<BulkProgress>();

        var results = await new BulkExecutor(gateway, NullLogger.Instance)
            .ExecuteAsync(plan, new SyncProgress(progress), TestContext.Current.CancellationToken);

        Assert.Equal(5, results.Count(r => r.Outcome == ItemOutcome.Succeeded));
        var failure = Assert.Single(results, r => r.Outcome == ItemOutcome.Failed);
        Assert.Contains("hybrid", failure.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(6, progress[^1].Completed);

        var after = await gateway.ListManagedDevicesAsync(null, TestContext.Current.CancellationToken);
        Assert.Equal($"PC-{targets[0].SerialNumber}", after.Single(d => d.Id == targets[0].Id).DeviceName);
    }

    [Fact]
    public async Task SkippedAndBlockedItemsAreNotExecuted()
    {
        var gateway = new RecordingGateway();
        var category = new DeviceCategory(Guid.NewGuid().ToString(), "Office", null);
        var plan = ActionPlanner.PlanSetCategory([TestDevices.Windows(category: "Office"), TestDevices.Windows()], category);

        var results = await new BulkExecutor(gateway, NullLogger.Instance).ExecuteAsync(plan, null, TestContext.Current.CancellationToken);

        Assert.Equal(1, gateway.Calls);
        Assert.Equal(ItemOutcome.Skipped, results[0].Outcome);
        Assert.Equal(ItemOutcome.Succeeded, results[1].Outcome);
    }

    [Fact]
    public async Task CancellationMarksRemainingItemsCancelled()
    {
        using var cts = new CancellationTokenSource();
        var gateway = new RecordingGateway { OnCall = calls => { if (calls == 2) { cts.Cancel(); } } };
        var plan = ActionPlanner.PlanSync(Enumerable.Range(0, 20).Select(_ => TestDevices.Windows()).ToList());

        var results = await new BulkExecutor(gateway, NullLogger.Instance).ExecuteAsync(plan, null, cts.Token, maxConcurrency: 1);

        Assert.Equal(20, results.Count);
        Assert.True(results.Count(r => r.Outcome == ItemOutcome.Cancelled) >= 17);
        Assert.True(gateway.Calls < 20);
    }

    [Fact]
    public async Task AuthenticationFailureStopsTheRun()
    {
        var gateway = new RecordingGateway { Throw = new AuthenticationFailedException("Sign-in or consent was cancelled.") };
        var plan = ActionPlanner.PlanSync(Enumerable.Range(0, 10).Select(_ => TestDevices.Windows()).ToList());

        var results = await new BulkExecutor(gateway, NullLogger.Instance).ExecuteAsync(plan, null, TestContext.Current.CancellationToken, maxConcurrency: 1);

        Assert.Equal(1, gateway.Calls);
        Assert.Single(results, r => r.Outcome == ItemOutcome.Failed);
        Assert.Equal(9, results.Count(r => r.Outcome == ItemOutcome.Cancelled));
    }

    /// <summary>Synchronous IProgress so assertions don't race the thread pool.</summary>
    private sealed class SyncProgress(List<BulkProgress> sink) : IProgress<BulkProgress>
    {
        public void Report(BulkProgress value)
        {
            lock (sink)
            {
                sink.Add(value);
            }
        }
    }
}

internal sealed class RecordingGateway : IIntuneGateway
{
    private int _calls;

    public int Calls => _calls;

    public Exception? Throw { get; init; }

    public Action<int>? OnCall { get; init; }

    public Exception? ProbeFailure { get; init; }

    public bool IsDemo => false;

    public Task<TenantInfo> GetOrganizationAsync(CancellationToken cancellationToken) => Task.FromResult(new TenantInfo("t", "Test tenant", "test.example"));

    public Task<SignedInUser> GetSignedInUserAsync(CancellationToken cancellationToken) => Task.FromResult(new SignedInUser("u", "Tester", "tester@test.example"));

    public Task<int> ProbeManagedDevicesAsync(CancellationToken cancellationToken) => ProbeFailure is null ? Task.FromResult(1) : Task.FromException<int>(ProbeFailure);

    public Task<IReadOnlyList<ManagedDeviceInfo>> ListManagedDevicesAsync(IProgress<int>? progress, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<ManagedDeviceInfo>>([]);

    public Task<IReadOnlyList<DeviceCategory>> ListDeviceCategoriesAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<DeviceCategory>>([]);

    public Task<DeviceStatus> GetDeviceStatusAsync(string managedDeviceId, CancellationToken cancellationToken) =>
        Task.FromResult(new DeviceStatus(managedDeviceId, "PC", null, null, []));

    public Task SyncDeviceAsync(string managedDeviceId, CancellationToken cancellationToken) => Record(cancellationToken);

    public Task SetDeviceNameAsync(string managedDeviceId, string deviceName, CancellationToken cancellationToken) => Record(cancellationToken);

    public Task SetDeviceCategoryAsync(string managedDeviceId, string categoryId, CancellationToken cancellationToken) => Record(cancellationToken);

    public Task<DeviceCategory> CreateDeviceCategoryAsync(string displayName, string? description, CancellationToken cancellationToken) =>
        Task.FromResult(new DeviceCategory(Guid.NewGuid().ToString(), displayName, description));

    public Task UpdateDeviceCategoryAsync(string categoryId, string displayName, string? description, CancellationToken cancellationToken) => Record(cancellationToken);

    public Task DeleteDeviceCategoryAsync(string categoryId, CancellationToken cancellationToken) => Record(cancellationToken);

    private Task Record(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var calls = Interlocked.Increment(ref _calls);
        OnCall?.Invoke(calls);
        return Throw is null ? Task.CompletedTask : Task.FromException(Throw);
    }
}

public class DiagnosticsTests
{
    [Theory]
    [InlineData("Example Company", "company.example", "Example Company (company.example)")]
    [InlineData("company.example", "company.example", "company.example")]
    [InlineData("COMPANY.example", "company.example", "COMPANY.example")]
    [InlineData("Example Company", null, "Example Company")]
    public void TenantNameIsNotRepeated(string name, string? domain, string expected) =>
        Assert.Equal(expected, ConnectionDiagnostics.DescribeTenant(new TenantInfo("t", name, domain)));

    [Fact]
    public async Task DemoTenantPassesAllChecks()
    {
        var report = await ConnectionDiagnostics.RunAsync(new DemoIntuneGateway(delay: (_, _) => Task.CompletedTask), [], cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(CheckStatus.Pass, report.Overall);
        Assert.True(report.CanReadDevices);
        Assert.Equal(6, report.Checks.Count);
    }

    [Fact]
    public async Task ForbiddenDeviceReadFailsWithIntuneRoleRemedy()
    {
        var gateway = new RecordingGateway { ProbeFailure = new GraphRequestException(HttpStatusCode.Forbidden, "Forbidden", "Denied.", "r1") };
        var report = await ConnectionDiagnostics.RunAsync(gateway, [GraphScopes.UserRead, GraphScopes.ManagedDevicesRead], cancellationToken: TestContext.Current.CancellationToken);

        var check = report.Checks.Single(c => c.Name == ConnectionDiagnostics.DeviceReadCheck);
        Assert.Equal(CheckStatus.Fail, check.Status);
        Assert.Contains("Intune role", check.Remedy, StringComparison.Ordinal);
        Assert.False(report.CanReadDevices);
        Assert.Equal(CheckStatus.Fail, report.Overall);
    }

    [Fact]
    public async Task MissingWriteScopesAreWarningsNotFailures()
    {
        var report = await ConnectionDiagnostics.RunAsync(new RecordingGateway(), ["User.Read", "DeviceManagementManagedDevices.Read.All"], cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(CheckStatus.Warning, report.Overall);
        Assert.Equal(CheckStatus.Warning, report.Checks.Single(c => c.Name == ConnectionDiagnostics.PrivilegedCheck).Status);
    }
}

public class PowerShellScriptBuilderTests
{
    [Theory]
    [InlineData("plain", "'plain'")]
    [InlineData("O'Brien", "'O''Brien'")]
    [InlineData("x\u2019; Remove-Item C:\\ -Recurse; '", "'x\u2019\u2019; Remove-Item C:\\ -Recurse; '''")]
    [InlineData("line\r\nbreak", "'linebreak'")]
    public void QuoteEscapesAllPowerShellSingleQuoteForms(string input, string expected) =>
        Assert.Equal(expected, PowerShellScriptBuilder.Quote(input));

    [Fact]
    public void RenameScriptSupportsWhatIfAndOnlyIncludesChanges()
    {
        var template = TestDevices.Template("PC-{serial}");
        var change = TestDevices.Windows(name: "OLD", serial: "SER1");
        var skip = TestDevices.Windows(name: "PC-SER2", serial: "SER2");
        var plan = ActionPlanner.PlanRenameFromTemplate([change, skip], template);

        var script = PowerShellScriptBuilder.Build(plan, "contoso.onmicrosoft.com", "0.1.0", DateTimeOffset.UnixEpoch);

        Assert.Contains("SupportsShouldProcess", script, StringComparison.Ordinal);
        Assert.Contains("DeviceManagementManagedDevices.PrivilegedOperations.All", script, StringComparison.Ordinal);
        Assert.Contains("/beta/deviceManagement/managedDevices/$($item.Id)/setDeviceName", script, StringComparison.Ordinal);
        Assert.Contains(change.Id, script, StringComparison.Ordinal);
        Assert.DoesNotContain(skip.Id, script, StringComparison.Ordinal);
        Assert.Contains("$TenantId = 'contoso.onmicrosoft.com'", script, StringComparison.Ordinal);
    }

    [Fact]
    public void InvalidTenantIsNotEmbedded()
    {
        var plan = ActionPlanner.PlanSync([TestDevices.Windows()]);
        var script = PowerShellScriptBuilder.Build(plan, "'; Remove-Item x; '", "0.1.0", DateTimeOffset.UnixEpoch);
        Assert.Contains("$TenantId = ''", script, StringComparison.Ordinal);
        Assert.DoesNotContain("Remove-Item", script, StringComparison.Ordinal);
    }
}

public class CsvWriterTests
{
    [Theory]
    [InlineData("=HYPERLINK(\"x\")", "\"'=HYPERLINK(\"\"x\"\")\"")]
    [InlineData("+61", "'+61")]
    [InlineData("-cmd", "'-cmd")]
    [InlineData("@SUM(A1)", "'@SUM(A1)")]
    [InlineData("a,b", "\"a,b\"")]
    [InlineData("LT-25ABC", "LT-25ABC")]
    public void EscapesFormulaInjectionAndQuotes(string input, string expected) =>
        Assert.Equal(expected, CsvWriter.Escape(input));

    [Fact]
    public void WritesHeaderAndRows()
    {
        var csv = CsvWriter.Write([TestDevices.Windows(name: "PC1")], [("Name", d => d.DeviceName), ("Serial", d => d.SerialNumber)]);
        Assert.StartsWith("Name,Serial\r\nPC1,0F12345ABCDE\r\n", csv, StringComparison.Ordinal);
    }
}

public class DeviceQueryTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void FacetsReflectLoadedDevices()
    {
        var devices = new[] { TestDevices.Windows(category: "Office"), TestDevices.Windows(category: null), TestDevices.Mac() };
        var facets = DeviceQuery.BuildFacets(devices, Now);

        var platform = facets.Single(f => f.Kind == FacetKind.Platform);
        Assert.Equal(new FacetValue("Windows", 2), platform.Values[0]);
        Assert.Contains(facets.Single(f => f.Kind == FacetKind.Category).Values, v => v.Value == DeviceQuery.NoneValue && v.Count == 2);
    }

    [Fact]
    public void FiltersCombineAndWithinFacetsOrAcrossFacets()
    {
        var office = TestDevices.Windows(name: "OFFICE-1", category: "Office");
        var sales = TestDevices.Windows(name: "SALES-1", category: "Sales");
        var mac = TestDevices.Mac(name: "Mac-1") with { DeviceCategoryDisplayName = "Office" };
        var selections = new Dictionary<FacetKind, IReadOnlySet<string>>
        {
            [FacetKind.Category] = new HashSet<string>(["Office", "Sales"], StringComparer.OrdinalIgnoreCase),
            [FacetKind.Platform] = new HashSet<string>(["Windows"], StringComparer.OrdinalIgnoreCase),
        };

        var result = DeviceQuery.Apply([office, sales, mac], null, selections, Now);
        Assert.Equal([office, sales], result);

        var searched = DeviceQuery.Apply([office, sales, mac], "sal", new Dictionary<FacetKind, IReadOnlySet<string>>(), Now);
        Assert.Equal([sales], searched);
    }

    [Theory]
    [InlineData(-2, "Last 24 hours")]
    [InlineData(-48, "1–7 days")]
    [InlineData(-24 * 10, "8–30 days")]
    [InlineData(-24 * 40, "More than 30 days")]
    public void SyncBuckets(int hours, string expected) =>
        Assert.Equal(expected, DeviceQuery.SyncBucket(Now.AddHours(hours), Now));

    [Fact]
    public void NeverSyncedBucket()
    {
        Assert.Equal("Never", DeviceQuery.SyncBucket(null, Now));
        Assert.Equal("Never", DeviceQuery.SyncBucket(DateTimeOffset.MinValue, Now));
    }
}

public class ConnectionSettingsTests
{
    [Theory]
    [InlineData("contoso.onmicrosoft.com", true)]
    [InlineData("8a4b1f0c-0000-4000-8000-000000000001", true)]
    [InlineData("00000000-0000-0000-0000-000000000000", false)]
    [InlineData("not a tenant", false)]
    [InlineData("https://evil.example", false)]
    [InlineData("", false)]
    public void TenantValidation(string tenant, bool valid) => Assert.Equal(valid, ConnectionSettings.IsValidTenant(tenant));

    [Fact]
    public void ClientIdMustBeGuid()
    {
        Assert.NotEmpty(new ConnectionSettings("contoso.onmicrosoft.com", "app").Validate());
        Assert.Empty(new ConnectionSettings(" contoso.onmicrosoft.com ", " 8a4b1f0c-0000-4000-8000-000000000001 ").Validate());
    }
}

public class ExecutorResilienceTests
{
    [Fact]
    public async Task TimeoutOnOneDeviceDoesNotAbortTheRun()
    {
        // HttpClient timeouts surface as TaskCanceledException without cancellation being requested.
        var gateway = new RecordingGateway { OnCall = calls => { if (calls == 2) { throw new TaskCanceledException("timeout"); } } };
        var plan = ActionPlanner.PlanSync(Enumerable.Range(0, 5).Select(_ => TestDevices.Windows()).ToList());

        var results = await new BulkExecutor(gateway, NullLogger.Instance).ExecuteAsync(plan, null, TestContext.Current.CancellationToken, maxConcurrency: 1);

        Assert.Equal(5, gateway.Calls);
        var failure = Assert.Single(results, r => r.Outcome == ItemOutcome.Failed);
        Assert.Contains("timed out", failure.Message, StringComparison.Ordinal);
        Assert.Equal(4, results.Count(r => r.Outcome == ItemOutcome.Succeeded));
    }

    [Fact]
    public async Task UnexpectedExceptionIsReportedPerDevice()
    {
        var gateway = new RecordingGateway { Throw = new InvalidOperationException("boom") };
        var plan = ActionPlanner.PlanSync([TestDevices.Windows(), TestDevices.Windows()]);

        var results = await new BulkExecutor(gateway, NullLogger.Instance).ExecuteAsync(plan, null, TestContext.Current.CancellationToken);

        Assert.All(results, r => Assert.Equal(ItemOutcome.Failed, r.Outcome));
    }
}

public class LogSanitizerTests
{
    [Theory]
    [InlineData("AADSTS50020: User account 'jane.doe@northbridge.example' does not exist", "AADSTS50020: User account '<redacted-email>' does not exist")]
    [InlineData("line1\r\nFAKE [Error] entry\nx", "line1 FAKE [Error] entry x")]
    [InlineData("PC-01 renamed", "PC-01 renamed")]
    [InlineData(null, "")]
    public void RedactsEmailsAndFlattensLines(string? input, string expected) => Assert.Equal(expected, LogSanitizer.Clean(input));
}
