// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

using GraphPilot.Core.Models;

namespace GraphPilot.Core.Actions;

public sealed record ManualGuidance(string Headline, IReadOnlyList<string> Steps, IReadOnlyList<string> Limitations, bool RecommendGraphRoute);

/// <summary>
/// Step-by-step instructions for doing a plan by hand in the Microsoft Intune admin center,
/// with honest limits so users know when the portal is impractical. Based on Microsoft Learn
/// "Bulk device actions", "Rename a device" and "Device categories" documentation (verified 2026-12-02).
/// </summary>
public static class ManualGuide
{
    public const int PortalBulkLimit = 100;
    public const string AdminCenterUrl = "https://intune.microsoft.com";

    public static ManualGuidance For(ActionPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var changes = plan.Changes.ToList();
        var batches = (int)Math.Ceiling(changes.Count / (double)PortalBulkLimit);
        var platforms = changes.Select(c => c.Device.Platform).Distinct().OrderBy(p => p).ToList();
        var platformText = string.Join(", ", platforms.Select(p => p.ToDisplayName()));

        return plan.Kind switch
        {
            BulkActionKind.Sync => Sync(changes.Count, batches, platforms, platformText),
            BulkActionKind.Rename => Rename(plan, changes.Count, batches, platforms, platformText),
            _ => Category(plan, changes.Count),
        };
    }

    private static ManualGuidance Sync(int count, int batches, List<DevicePlatform> platforms, string platformText)
    {
        var steps = new List<string>
        {
            $"Open the Microsoft Intune admin center ({AdminCenterUrl}).",
            "Go to Devices > All devices > Bulk device actions.",
            "On Basics, choose the OS, then Device action: Sync.",
            $"On Devices, select up to {PortalBulkLimit} devices, then Review + create > Create.",
        };
        if (platforms.Count > 1)
        {
            steps.Add($"Repeat for each OS in your selection ({platformText}).");
        }

        var limits = new List<string> { $"Each bulk action accepts up to {PortalBulkLimit} devices; your {count} device(s) need about {batches} run(s) per OS." };
        if (platforms.Contains(DevicePlatform.Android))
        {
            limits.Add("Bulk Sync is not listed for Android: Android devices must be synced one at a time (device > Sync).");
        }

        return new ManualGuidance("Sync with Intune bulk device actions", steps, limits, RecommendGraphRoute: batches > 3 || platforms.Contains(DevicePlatform.Android));
    }

    private static ManualGuidance Rename(ActionPlan plan, int count, int batches, List<DevicePlatform> platforms, string platformText)
    {
        var portalTemplate = plan.Template?.ToPortalTemplate();
        var steps = new List<string> { $"Open the Microsoft Intune admin center ({AdminCenterUrl})." };
        var limits = new List<string>();

        if (portalTemplate is not null)
        {
            steps.Add("Go to Devices > All devices > Bulk device actions.");
            steps.Add("On Basics, choose the OS, then Device action: Rename.");
            steps.Add($"Enter the name template: {portalTemplate}");
            steps.Add($"On Devices, select up to {PortalBulkLimit} devices, then Review + create > Create.");
            if (platforms.Count > 1)
            {
                steps.Add($"Repeat for each OS in your selection ({platformText}).");
            }

            limits.Add($"Your {count} device(s) need about {batches} bulk run(s) per OS.");
        }
        else
        {
            steps.Add("Go to Devices > All devices and open the device.");
            steps.Add("Select ... (More) > Rename device, enter the new name from the preview, then Rename.");
            steps.Add("Repeat for each device.");
            limits.Add("Bulk device actions can't be used: the portal's bulk rename only accepts a template made of text plus {{serialnumber}} or {{rand:x}}, and your naming rule can't be expressed that way.");
            limits.Add($"That is {count} separate rename dialogs. Use the Graph route or the PowerShell script instead: they apply every name without per-device prompts.");
        }

        limits.Add("iOS/iPadOS devices must be supervised. Hybrid Microsoft Entra joined Windows devices can't be renamed from Intune.");
        limits.Add("An iOS/iPadOS enrollment profile's device name template can revert the name at the next sync.");
        return new ManualGuidance("Rename in the Intune admin center", steps, limits, RecommendGraphRoute: portalTemplate is null || batches > 3);
    }

    private static ManualGuidance Category(ActionPlan plan, int count)
    {
        var name = plan.TargetCategory?.DisplayName ?? "the category";
        var steps = new List<string>
        {
            $"Open the Microsoft Intune admin center ({AdminCenterUrl}).",
            "Go to Devices > All devices and select a device.",
            $"Select Properties, set Device category to \"{name}\", then Save.",
            "Repeat for each device.",
        };
        var limits = new List<string>
        {
            "Microsoft's documentation describes no portal bulk method for device categories: each device is changed individually.",
            $"That is {count} separate edits. The Graph route or PowerShell script changes them all in one run.",
        };
        return new ManualGuidance("Change categories in the Intune admin center", steps, limits, RecommendGraphRoute: count > 5);
    }
}
