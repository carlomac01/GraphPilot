// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

using System.Net;
using GraphPilot.Core.Actions;
using GraphPilot.Core.Auth;
using GraphPilot.Core.Graph;
using GraphPilot.Core.Models;
using GraphPilot.Presentation.Services;
using GraphPilot.Presentation.ViewModels;
using Microsoft.Extensions.Logging.Abstractions;

namespace GraphPilot.Core.Tests;

public class DeviceCategoryGatewayTests
{
    private static (GraphIntuneGateway Gateway, FakeHandler Handler, List<IReadOnlyList<string>> Scopes) Create()
    {
        var handler = new FakeHandler();
        var scopes = new List<IReadOnlyList<string>>();
        var client = new GraphHttpClient(new HttpClient(handler), (s, _) => { scopes.Add(s); return Task.FromResult("t"); }, NullLogger.Instance, (_, _) => Task.CompletedTask);
        return (new GraphIntuneGateway(client), handler, scopes);
    }

    [Fact]
    public async Task CreatePostsNameAndDescriptionWithReadWriteScope()
    {
        var (gateway, handler, scopes) = Create();
        var id = Guid.NewGuid().ToString();
        handler.Enqueue(HttpStatusCode.Created, $$"""{"id":"{{id}}","displayName":"Sales laptops 2026","description":"Spring rollout"}""");

        var created = await gateway.CreateDeviceCategoryAsync("  Sales laptops 2026 ", "Spring rollout", TestContext.Current.CancellationToken);

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://graph.microsoft.com/v1.0/deviceManagement/deviceCategories", request.Uri.ToString());
        Assert.Contains("\"displayName\":\"Sales laptops 2026\"", request.Body, StringComparison.Ordinal);
        Assert.Contains("\"description\":\"Spring rollout\"", request.Body, StringComparison.Ordinal);
        Assert.Equal(GraphScopes.ReadWrite, scopes.Single());
        Assert.Equal(id, created.Id);
    }

    [Fact]
    public async Task CreateIsNotRetriedAfterServerErrorSoNoDuplicateIsMade()
    {
        var (gateway, handler, _) = Create();
        handler.Enqueue(HttpStatusCode.ServiceUnavailable).Enqueue(HttpStatusCode.Created, """{"id":"00000000-0000-0000-0000-000000000001"}""");

        await Assert.ThrowsAsync<GraphRequestException>(() => gateway.CreateDeviceCategoryAsync("X", null, TestContext.Current.CancellationToken));
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task CreateIsRetriedAfterThrottling()
    {
        var (gateway, handler, _) = Create();
        handler.Enqueue(HttpStatusCode.TooManyRequests).Enqueue(HttpStatusCode.Created, """{"id":"00000000-0000-0000-0000-000000000001","displayName":"X"}""");

        var created = await gateway.CreateDeviceCategoryAsync("X", null, TestContext.Current.CancellationToken);

        Assert.Equal(2, handler.Requests.Count);
        Assert.Equal("X", created.DisplayName);
    }

    [Fact]
    public async Task UpdatePatchesAndDeleteDeletesTheCategory()
    {
        var (gateway, handler, scopes) = Create();
        handler.Enqueue(HttpStatusCode.OK).Enqueue(HttpStatusCode.NoContent, string.Empty);
        var id = Guid.NewGuid().ToString();

        await gateway.UpdateDeviceCategoryAsync(id, "Office 2026", null, TestContext.Current.CancellationToken);
        await gateway.DeleteDeviceCategoryAsync(id, TestContext.Current.CancellationToken);

        Assert.Equal(HttpMethod.Patch, handler.Requests[0].Method);
        Assert.EndsWith($"/v1.0/deviceManagement/deviceCategories/{id}", handler.Requests[0].Uri.ToString(), StringComparison.Ordinal);
        Assert.Contains("\"displayName\":\"Office 2026\"", handler.Requests[0].Body, StringComparison.Ordinal);
        Assert.Equal(HttpMethod.Delete, handler.Requests[1].Method);
        Assert.EndsWith($"/v1.0/deviceManagement/deviceCategories/{id}", handler.Requests[1].Uri.ToString(), StringComparison.Ordinal);
        Assert.All(scopes, s => Assert.Equal(GraphScopes.ReadWrite, s));
    }

    [Fact]
    public async Task RejectsNonGuidCategoryIdsBeforeSending()
    {
        var (gateway, handler, _) = Create();
        await Assert.ThrowsAnyAsync<ArgumentException>(() => gateway.DeleteDeviceCategoryAsync("../managedDevices", TestContext.Current.CancellationToken));
        Assert.Empty(handler.Requests);
    }
}

public class DeviceCategoryRulesTests
{
    private static readonly DeviceCategory[] Existing =
    [
        new("00000000-0000-0000-0000-000000000001", "Office laptops", null),
        new("00000000-0000-0000-0000-000000000002", "Shared iPads", "Shared"),
    ];

    [Theory]
    [InlineData("", "Enter a name")]
    [InlineData("   ", "Enter a name")]
    [InlineData("office laptops", "already exists")]
    [InlineData(" Shared iPads ", "already exists")]
    [InlineData("Tab\there", "control characters")]
    public void RejectsBadNames(string name, string expected) =>
        Assert.Contains(expected, DeviceCategoryRules.Validate(name, null, Existing), StringComparison.Ordinal);

    [Fact]
    public void AcceptsNewNamesAndTheEditedCategoryKeepingItsName()
    {
        Assert.Null(DeviceCategoryRules.Validate("Sales laptops 2026", "Spring\nrollout", Existing));
        Assert.Null(DeviceCategoryRules.Validate("Office laptops", "New description", Existing, exceptId: Existing[0].Id));
        Assert.NotNull(DeviceCategoryRules.Validate(new string('x', DeviceCategoryRules.MaxNameLength + 1), null, Existing));
    }

    [Fact]
    public void CountsDevicesPerCategoryAndUnassigned()
    {
        ManagedDeviceInfo Device(string? category) => new() { Id = Guid.NewGuid().ToString(), DeviceName = "PC", DeviceCategoryDisplayName = category };
        var devices = new[] { Device("Office laptops"), Device("office laptops"), Device("Shared iPads"), Device(null), Device("Unknown") };

        var (counts, unassigned) = DeviceCategoryRules.CountDevices(devices, Existing);

        Assert.Equal(2, counts[Existing[0].Id]);
        Assert.Equal(1, counts[Existing[1].Id]);
        Assert.Equal(2, unassigned);
    }

    [Fact]
    public void PowerShellQuotesNamesAndIncludesSelectedId()
    {
        var script = DeviceCategoryRules.PowerShell(new DeviceCategory("00000000-0000-0000-0000-000000000009", "O'Brien's devices", null));

        Assert.Contains("New-MgDeviceManagementDeviceCategory", script, StringComparison.Ordinal);
        Assert.Contains("-DeviceCategoryId '00000000-0000-0000-0000-000000000009' -DisplayName 'O''Brien''s devices'", script, StringComparison.Ordinal);
        Assert.Contains("Remove-MgDeviceManagementDeviceCategory -DeviceCategoryId '00000000-0000-0000-0000-000000000009' -Confirm", script, StringComparison.Ordinal);
        Assert.DoesNotContain("Remove-Mg", DeviceCategoryRules.PowerShell(null), StringComparison.Ordinal);
    }
}

public class DemoCategoryTests
{
    [Fact]
    public async Task RenameFollowsThroughToDevicesAndDeleteUnassignsThem()
    {
        var ct = TestContext.Current.CancellationToken;
        var demo = new DemoIntuneGateway(delay: (_, _) => Task.CompletedTask);
        var spare = (await demo.ListDeviceCategoriesAsync(ct)).Single(c => c.DisplayName == "Spare devices");
        var spareCount = (await demo.ListManagedDevicesAsync(null, ct)).Count(d => d.DeviceCategoryDisplayName == "Spare devices");
        Assert.True(spareCount > 0);

        await demo.UpdateDeviceCategoryAsync(spare.Id, "Spare pool", "IT", ct);
        var devices = await demo.ListManagedDevicesAsync(null, ct);
        Assert.Equal(spareCount, devices.Count(d => d.DeviceCategoryDisplayName == "Spare pool"));
        Assert.DoesNotContain(devices, d => d.DeviceCategoryDisplayName == "Spare devices");

        await demo.DeleteDeviceCategoryAsync(spare.Id, ct);
        Assert.DoesNotContain(await demo.ListDeviceCategoriesAsync(ct), c => c.Id == spare.Id);
        Assert.DoesNotContain(await demo.ListManagedDevicesAsync(null, ct), d => d.DeviceCategoryDisplayName == "Spare pool");

        var created = await demo.CreateDeviceCategoryAsync("New", null, ct);
        Assert.Contains(await demo.ListDeviceCategoriesAsync(ct), c => c.Id == created.Id);
    }
}

public class CategoriesViewModelTests
{
    private static async Task<(Session Session, TempFolder Temp, FakeUi Ui, CategoriesViewModel Vm, DevicesViewModel Devices)> CreateAsync()
    {
        var temp = new TempFolder();
        var auth = new MsalAuthService(Path.Combine(temp.Path, "auth"), NullLogger<MsalAuthService>.Instance);
        var session = new Session(auth, NullLoggerFactory.Instance);
        var ui = new FakeUi();
        var devices = new DevicesViewModel(session, ui, ui, NullLogger<DevicesViewModel>.Instance);
        var vm = new CategoriesViewModel(session, devices, ui, ui, ui, NullLogger<CategoriesViewModel>.Instance);
        await session.UseDemoAsync();
        await devices.RefreshAsync();
        await vm.EnsureCurrentAsync();
        return (session, temp, ui, vm, devices);
    }

    [Fact]
    public async Task LoadsCategoriesWithDeviceCounts()
    {
        var (session, temp, _, vm, _) = await CreateAsync();
        using (temp)
        using (session)
        {
            Assert.Equal(4, vm.Rows.Count);
            var spare = vm.Rows.Single(r => r.Name == "Spare devices");
            Assert.Equal(18, spare.DeviceCount);
            Assert.Contains("without a category", vm.SummaryText, StringComparison.Ordinal);
            Assert.True(vm.CreateCommand.CanExecute(null));
            Assert.False(vm.RenameCommand.CanExecute(null));
        }
    }

    [Fact]
    public async Task CreatesAndSelectsANewCategory()
    {
        var (session, temp, ui, vm, _) = await CreateAsync();
        using (temp)
        using (session)
        {
            ui.PromptAnswers.Enqueue(["Sales laptops 2026", ""]);
            var before = session.DataVersion;

            await vm.CreateCommand.ExecuteAsync(null);

            Assert.Equal(5, vm.Rows.Count);
            Assert.Equal("Sales laptops 2026", vm.SelectedName);
            Assert.Equal(StatusSeverity.Success, vm.StatusSeverity);
            Assert.True(session.DataVersion > before);
        }
    }

    [Fact]
    public async Task DuplicateNameIsRejectedByTheDialog()
    {
        var (session, temp, ui, vm, _) = await CreateAsync();
        using (temp)
        using (session)
        {
            ui.PromptAnswers.Enqueue(["spare DEVICES", ""]);

            await vm.CreateCommand.ExecuteAsync(null);

            Assert.Contains(ui.PromptErrors, e => e.Contains("already exists", StringComparison.Ordinal));
            Assert.Equal(4, vm.Rows.Count);
        }
    }

    [Fact]
    public async Task RenameNeedsConfirmationAndWarnsAboutDynamicGroups()
    {
        var (session, temp, ui, vm, devices) = await CreateAsync();
        using (temp)
        using (session)
        {
            vm.SelectedIndex = vm.Rows.ToList().FindIndex(r => r.Name == "Spare devices");
            ui.ConfirmResult = false;
            ui.PromptAnswers.Enqueue(["Spare pool", ""]);
            await vm.RenameCommand.ExecuteAsync(null);
            Assert.Contains(vm.Rows, r => r.Name == "Spare devices");
            Assert.Contains("confirm:Rename \"Spare devices\" to \"Spare pool\"?", ui.Calls);

            ui.ConfirmResult = true;
            ui.PromptAnswers.Enqueue(["Spare pool", ""]);
            await vm.RenameCommand.ExecuteAsync(null);

            Assert.Contains(vm.Rows, r => r.Name == "Spare pool");
            Assert.Equal("Spare pool", vm.SelectedName);
            Assert.Equal(18, vm.Rows.Single(r => r.Name == "Spare pool").DeviceCount);
            Assert.Equal(18, devices.LoadedDevices.Count(d => d.DeviceCategoryDisplayName == "Spare pool"));
        }
    }

    [Fact]
    public async Task DeleteNeedsConfirmationThenUnassignsDevices()
    {
        var (session, temp, ui, vm, devices) = await CreateAsync();
        using (temp)
        using (session)
        {
            vm.SelectedIndex = vm.Rows.ToList().FindIndex(r => r.Name == "Spare devices");
            ui.ConfirmResult = false;
            await vm.DeleteCommand.ExecuteAsync(null);
            Assert.Equal(4, vm.Rows.Count);

            vm.SelectedIndex = vm.Rows.ToList().FindIndex(r => r.Name == "Spare devices");
            ui.ConfirmResult = true;
            await vm.DeleteCommand.ExecuteAsync(null);

            Assert.Equal(3, vm.Rows.Count);
            Assert.False(vm.HasSelection);
            Assert.DoesNotContain(devices.LoadedDevices, d => d.DeviceCategoryDisplayName == "Spare devices");
        }
    }

    [Fact]
    public async Task SetCategoryActionCanCreateAndSelectACategory()
    {
        var (session, temp, ui, _, devices) = await CreateAsync();
        using (temp)
        using (session)
        {
            var action = new ActionViewModel(session, ui, ui, ui, ui, new MemorySettings(), new TaskHistory(), NullLogger<ActionViewModel>.Instance);
            await action.LoadAsync(BulkActionKind.SetCategory, devices.LoadedDevices.Take(3).ToList());
            ui.PromptAnswers.Enqueue(["Sales laptops 2026", "Spring rollout"]);

            await action.NewCategoryCommand.ExecuteAsync(null);

            Assert.Equal("Sales laptops 2026", action.SelectedCategory?.DisplayName);
            Assert.NotNull(action.Plan);
            Assert.Equal(3, action.Plan!.ChangeCount);
        }
    }
}
