// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

using GraphPilot.Core.Actions;
using GraphPilot.Core.Models;

namespace GraphPilot.Core.Tests;

public class ActionPlannerTests
{
    private static NameTemplate Template(string text) => TestDevices.Template(text);

    [Fact]
    public void RenameSkipsDevicesAlreadyCorrectAndBlocksInvalid()
    {
        var correct = TestDevices.Windows(name: "LT-25345ABCDE", serial: "0F12345ABCDE");
        var needsRename = TestDevices.Windows(name: "DESKTOP-1", serial: "0F12999ZZZZZ");
        var noSerial = TestDevices.Windows(serial: null);
        var unsupervised = TestDevices.Ipad(supervised: false);

        var plan = ActionPlanner.PlanRenameFromTemplate([correct, needsRename, noSerial, unsupervised], Template("LT-25{serial:4+}"));

        Assert.Equal(PlanItemStatus.Skip, plan.Items[0].Status);
        Assert.Equal(PlanItemStatus.WillChange, plan.Items[1].Status);
        Assert.Equal("LT-25999ZZZZZ", plan.Items[1].ProposedValue);
        Assert.Equal(PlanItemStatus.Blocked, plan.Items[2].Status);
        Assert.Equal(PlanItemStatus.Blocked, plan.Items[3].Status);
        Assert.Equal(1, plan.ChangeCount);
    }

    [Fact]
    public void DuplicateNamesBlockWindowsButOnlyWarnElsewhere()
    {
        var windows = new[] { TestDevices.Windows(serial: "XX00SAME"), TestDevices.Windows(serial: "YY00SAME") };
        var windowsPlan = ActionPlanner.PlanRenameFromTemplate(windows, Template("PC-{serial:4+}"));
        Assert.All(windowsPlan.Items, i => Assert.Equal(PlanItemStatus.Blocked, i.Status));

        var macs = new[] { TestDevices.Mac(serial: "XX00SAME"), TestDevices.Mac(serial: "YY00SAME") };
        var macPlan = ActionPlanner.PlanRenameFromTemplate(macs, Template("Mac-{serial:4+}"));
        Assert.All(macPlan.Items, i =>
        {
            Assert.Equal(PlanItemStatus.WillChange, i.Status);
            Assert.Contains("same name", i.Note, StringComparison.OrdinalIgnoreCase);
        });
    }

    [Fact]
    public void MappingOnlyIncludesListedSerials()
    {
        var listed = TestDevices.Mac(name: "MacBook Air", serial: "FVF111");
        var unlisted = TestDevices.Mac(serial: "FVF999");
        var plan = ActionPlanner.PlanRenameFromMapping([listed, unlisted], new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["fvf111"] = "Spare-Laptop-01" });
        var item = Assert.Single(plan.Items);
        Assert.Equal(listed.Id, item.Device.Id);
        Assert.Equal("Spare-Laptop-01", item.ProposedValue);
    }

    [Fact]
    public void CategorySkipsDevicesAlreadyInCategory()
    {
        var category = new DeviceCategory(Guid.NewGuid().ToString(), "Office laptops", null);
        var plan = ActionPlanner.PlanSetCategory([TestDevices.Windows(category: "office laptops"), TestDevices.Windows(category: null)], category);
        Assert.Equal(PlanItemStatus.Skip, plan.Items[0].Status);
        Assert.Equal(PlanItemStatus.WillChange, plan.Items[1].Status);
        Assert.Equal("(none)", plan.Items[1].CurrentValue);
    }

    [Fact]
    public void RequiredScopesFollowLeastPrivilege()
    {
        Assert.Contains(Graph.GraphScopes.ManagedDevicesPrivileged, ActionPlan.RequiredScopes(BulkActionKind.Rename));
        Assert.Contains(Graph.GraphScopes.ManagedDevicesPrivileged, ActionPlan.RequiredScopes(BulkActionKind.Sync));
        Assert.Equal([Graph.GraphScopes.ManagedDevicesReadWrite], ActionPlan.RequiredScopes(BulkActionKind.SetCategory));
    }
}

public class ManualGuideTests
{
    [Fact]
    public void PortalTemplateOfferedWhenTemplateUsesFullSerial()
    {
        var template = TestDevices.Template("SPARE-{serial}");
        var plan = ActionPlanner.PlanRenameFromTemplate([TestDevices.Windows()], template);
        var guide = ManualGuide.For(plan);
        Assert.Contains(guide.Steps, s => s.Contains("SPARE-{{serialnumber}}", StringComparison.Ordinal));
        Assert.False(guide.RecommendGraphRoute);
    }

    [Fact]
    public void CustomSerialSliceRecommendsGraphRoute()
    {
        var template = TestDevices.Template("LT-25{serial:4+}");
        var plan = ActionPlanner.PlanRenameFromTemplate([TestDevices.Windows()], template);
        var guide = ManualGuide.For(plan);
        Assert.True(guide.RecommendGraphRoute);
        Assert.Contains(guide.Limitations, s => s.Contains("can't be expressed", StringComparison.Ordinal));
        Assert.DoesNotContain(guide.Steps, s => s.Contains("Bulk device actions", StringComparison.Ordinal));
    }

    [Fact]
    public void SyncBatchesAreCountedPer100()
    {
        var devices = Enumerable.Range(0, 250).Select(_ => TestDevices.Windows()).ToList();
        var guide = ManualGuide.For(ActionPlanner.PlanSync(devices));
        Assert.Contains(guide.Limitations, l => l.Contains("about 3 run(s)", StringComparison.Ordinal));
    }

    [Fact]
    public void AndroidSyncCallsOutNoBulkOption()
    {
        var android = TestDevices.Windows() with { OperatingSystem = "Android" };
        var guide = ManualGuide.For(ActionPlanner.PlanSync([android]));
        Assert.Contains(guide.Limitations, l => l.Contains("Android", StringComparison.Ordinal));
        Assert.True(guide.RecommendGraphRoute);
    }
}
