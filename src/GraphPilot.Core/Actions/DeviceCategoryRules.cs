// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text;
using GraphPilot.Core.Models;

namespace GraphPilot.Core.Actions;

/// <summary>Validation, usage counts and PowerShell equivalents for managing Intune device categories.</summary>
public static class DeviceCategoryRules
{
    /// <summary>GraphPilot's own sanity limits (Intune doesn't document one); generous for real category names.</summary>
    public const int MaxNameLength = 128;

    public const int MaxDescriptionLength = 1024;

    public const string AdminCenterPath = "Devices > Manage devices > Device categories";

    /// <summary>Returns a plain-language problem with the proposed name and description, or null when they are fine.</summary>
    /// <param name="exceptId">The category being edited, so it doesn't count as its own duplicate.</param>
    public static string? Validate(string? name, string? description, IEnumerable<DeviceCategory> existing, string? exceptId = null)
    {
        ArgumentNullException.ThrowIfNull(existing);
        var trimmed = name?.Trim() ?? string.Empty;
        if (trimmed.Length == 0)
        {
            return "Enter a name for the category.";
        }

        if (trimmed.Length > MaxNameLength)
        {
            return $"Use a name of {MaxNameLength} characters or fewer.";
        }

        if ((description?.Length ?? 0) > MaxDescriptionLength)
        {
            return $"Use a description of {MaxDescriptionLength} characters or fewer.";
        }

        if (trimmed.Any(char.IsControl) || (description?.Any(c => char.IsControl(c) && c is not '\r' and not '\n') ?? false))
        {
            return "Remove tabs and other control characters.";
        }

        var duplicate = existing.FirstOrDefault(c =>
            !string.Equals(c.Id, exceptId, StringComparison.OrdinalIgnoreCase)
            && string.Equals(c.DisplayName.Trim(), trimmed, StringComparison.OrdinalIgnoreCase));
        return duplicate is null ? null : $"A category named \"{duplicate.DisplayName}\" already exists.";
    }

    /// <summary>Counts loaded devices per category ID. Devices whose category matches none of the categories are unassigned.</summary>
    public static (IReadOnlyDictionary<string, int> ByCategoryId, int Unassigned) CountDevices(
        IReadOnlyCollection<ManagedDeviceInfo> devices, IReadOnlyCollection<DeviceCategory> categories)
    {
        ArgumentNullException.ThrowIfNull(devices);
        ArgumentNullException.ThrowIfNull(categories);
        var idByName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var category in categories)
        {
            idByName.TryAdd(category.DisplayName, category.Id);
        }

        var counts = categories.ToDictionary(c => c.Id, _ => 0, StringComparer.OrdinalIgnoreCase);
        var unassigned = 0;
        foreach (var device in devices)
        {
            if (device.DeviceCategoryDisplayName is { } name && idByName.TryGetValue(name, out var id))
            {
                counts[id]++;
            }
            else
            {
                unassigned++;
            }
        }

        return (counts, unassigned);
    }

    /// <summary>Microsoft Graph PowerShell commands that do the same as GraphPilot's category buttons.</summary>
    public static string PowerShell(DeviceCategory? selected)
    {
        var script = new StringBuilder()
            .AppendLine("# Manage Intune device categories with Microsoft Graph PowerShell (Microsoft.Graph.DeviceManagement module).")
            .AppendLine("Connect-MgGraph -Scopes 'DeviceManagementManagedDevices.ReadWrite.All' -NoWelcome")
            .AppendLine()
            .AppendLine("# List categories")
            .AppendLine("Get-MgDeviceManagementDeviceCategory -All | Select-Object Id, DisplayName, Description")
            .AppendLine()
            .AppendLine("# Create a category")
            .AppendLine("New-MgDeviceManagementDeviceCategory -DisplayName 'New category' -Description ''");

        if (selected is not null)
        {
            var id = PowerShellScriptBuilder.Quote(selected.Id);
            script
                .AppendLine()
                .AppendLine("# Rename the selected category (update any Entra dynamic group rules that use the old name)")
                .AppendLine(CultureInfo.InvariantCulture, $"Update-MgDeviceManagementDeviceCategory -DeviceCategoryId {id} -DisplayName {PowerShellScriptBuilder.Quote(selected.DisplayName)} -Description {PowerShellScriptBuilder.Quote(selected.Description ?? string.Empty)}")
                .AppendLine()
                .AppendLine("# Delete the selected category (its devices become unassigned)")
                .AppendLine(CultureInfo.InvariantCulture, $"Remove-MgDeviceManagementDeviceCategory -DeviceCategoryId {id} -Confirm");
        }

        return script.ToString();
    }
}
