// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

using GraphPilot.Core.Models;

namespace GraphPilot.Core.Actions;

public enum BulkActionKind
{
    Sync,
    Rename,
    SetCategory,
}

public enum PlanItemStatus
{
    /// <summary>The change will be made.</summary>
    WillChange,

    /// <summary>Nothing to do (already in the desired state).</summary>
    Skip,

    /// <summary>The change can't or shouldn't be made; see the note.</summary>
    Blocked,
}

public sealed record PlanItem(ManagedDeviceInfo Device, string CurrentValue, string ProposedValue, PlanItemStatus Status, string? Note = null);

/// <summary>A reviewed list of intended changes. Nothing is executed until the user confirms it.</summary>
public sealed record ActionPlan(BulkActionKind Kind, string Summary, IReadOnlyList<PlanItem> Items, DeviceCategory? TargetCategory = null, NameTemplate? Template = null)
{
    public int ChangeCount => Items.Count(i => i.Status == PlanItemStatus.WillChange);

    public int SkipCount => Items.Count(i => i.Status == PlanItemStatus.Skip);

    public int BlockedCount => Items.Count(i => i.Status == PlanItemStatus.Blocked);

    public IEnumerable<PlanItem> Changes => Items.Where(i => i.Status == PlanItemStatus.WillChange);

    /// <summary>Delegated Graph permissions needed to execute this kind of action.</summary>
    public static IReadOnlyList<string> RequiredScopes(BulkActionKind kind) =>
        kind == BulkActionKind.SetCategory ? Graph.GraphScopes.ReadWrite : Graph.GraphScopes.PrivilegedOperations;

    public static string Title(BulkActionKind kind) => kind switch
    {
        BulkActionKind.Sync => "Sync devices",
        BulkActionKind.Rename => "Rename devices",
        BulkActionKind.SetCategory => "Set device category",
        _ => kind.ToString(),
    };
}

/// <summary>Builds action plans from a device selection.</summary>
public static class ActionPlanner
{
    public static ActionPlan PlanSync(IReadOnlyList<ManagedDeviceInfo> devices)
    {
        ArgumentNullException.ThrowIfNull(devices);
        var items = devices.Select(d => new PlanItem(
            d,
            d.LastSyncDateTime is { } last ? $"Last check-in {last.ToLocalTime():g}" : "Never checked in",
            "Sync requested",
            PlanItemStatus.WillChange)).ToList();
        return new ActionPlan(BulkActionKind.Sync, $"Ask {items.Count} device(s) to check in with Intune now.", items);
    }

    public static ActionPlan PlanRenameFromTemplate(IReadOnlyList<ManagedDeviceInfo> devices, NameTemplate template)
    {
        ArgumentNullException.ThrowIfNull(devices);
        ArgumentNullException.ThrowIfNull(template);
        var proposals = devices.Select((d, index) =>
        {
            var name = template.Render(d, index + 1, out var problem);
            return (Device: d, Name: name, Problem: problem);
        }).ToList();

        return BuildRenamePlan(proposals, $"Rename using template \"{template.Text}\".", template);
    }

    public static ActionPlan PlanRenameFromMapping(IReadOnlyList<ManagedDeviceInfo> devices, IReadOnlyDictionary<string, string> serialToName)
    {
        ArgumentNullException.ThrowIfNull(devices);
        ArgumentNullException.ThrowIfNull(serialToName);
        var proposals = devices
            .Where(d => d.SerialNumber is not null && serialToName.ContainsKey(d.SerialNumber.Trim()))
            .Select(d => (Device: d, Name: (string?)serialToName[d.SerialNumber!.Trim()], Problem: (string?)null))
            .ToList();

        return BuildRenamePlan(proposals, $"Rename from a list of {serialToName.Count} serial number(s).", null);
    }

    public static ActionPlan PlanSetCategory(IReadOnlyList<ManagedDeviceInfo> devices, DeviceCategory category)
    {
        ArgumentNullException.ThrowIfNull(devices);
        ArgumentNullException.ThrowIfNull(category);
        var items = devices.Select(d =>
        {
            var current = string.IsNullOrWhiteSpace(d.DeviceCategoryDisplayName) ? "(none)" : d.DeviceCategoryDisplayName!;
            return string.Equals(current, category.DisplayName, StringComparison.OrdinalIgnoreCase)
                ? new PlanItem(d, current, category.DisplayName, PlanItemStatus.Skip, "Already in this category.")
                : new PlanItem(d, current, category.DisplayName, PlanItemStatus.WillChange);
        }).ToList();
        return new ActionPlan(BulkActionKind.SetCategory, $"Set category to \"{category.DisplayName}\".", items, category);
    }

    private static ActionPlan BuildRenamePlan(List<(ManagedDeviceInfo Device, string? Name, string? Problem)> proposals, string summary, NameTemplate? template)
    {
        // Duplicate names matter on Windows (AD/NetBIOS conflicts); elsewhere they are allowed but worth flagging.
        var duplicateNames = proposals
            .Where(p => p.Name is not null)
            .GroupBy(p => p.Name!, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1)
            .Select(g => g.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var items = new List<PlanItem>(proposals.Count);
        foreach (var (device, name, problem) in proposals)
        {
            if (name is null)
            {
                items.Add(new PlanItem(device, device.DeviceName, "—", PlanItemStatus.Blocked, problem));
                continue;
            }

            if (string.Equals(device.DeviceName, name, StringComparison.Ordinal))
            {
                items.Add(new PlanItem(device, device.DeviceName, name, PlanItemStatus.Skip, "Already has this name."));
                continue;
            }

            var check = DeviceNameRules.Check(device, name);
            if (!check.IsAllowed)
            {
                items.Add(new PlanItem(device, device.DeviceName, name, PlanItemStatus.Blocked, check.Problem));
                continue;
            }

            var isDuplicate = duplicateNames.Contains(name);
            if (isDuplicate && device.Platform == DevicePlatform.Windows)
            {
                items.Add(new PlanItem(device, device.DeviceName, name, PlanItemStatus.Blocked, "Another selected Windows device would get the same name."));
                continue;
            }

            var note = isDuplicate ? "Another selected device would get the same name." : check.Warning;
            items.Add(new PlanItem(device, device.DeviceName, name, PlanItemStatus.WillChange, note));
        }

        return new ActionPlan(BulkActionKind.Rename, summary, items, Template: template);
    }
}
