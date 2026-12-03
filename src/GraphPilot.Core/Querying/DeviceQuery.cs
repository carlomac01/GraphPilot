// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

using GraphPilot.Core.Models;

namespace GraphPilot.Core.Querying;

public enum FacetKind
{
    Platform,
    DeviceType,
    Category,
    Model,
    Ownership,
    Compliance,
    LastSync,
}

public sealed record FacetValue(string Value, int Count);

public sealed record Facet(FacetKind Kind, string Title, IReadOnlyList<FacetValue> Values);

/// <summary>Builds filter options from the devices actually present in the tenant, and applies filters.</summary>
public static class DeviceQuery
{
    public const string NoneValue = "(none)";

    public static readonly IReadOnlyList<string> LastSyncBuckets = ["Last 24 hours", "1–7 days", "8–30 days", "More than 30 days", "Never"];

    public static string Title(FacetKind kind) => kind switch
    {
        FacetKind.Platform => "Platform",
        FacetKind.DeviceType => "Device type",
        FacetKind.Category => "Device category",
        FacetKind.Model => "Model",
        FacetKind.Ownership => "Ownership",
        FacetKind.Compliance => "Compliance",
        FacetKind.LastSync => "Last check-in",
        _ => kind.ToString(),
    };

    public static string ValueOf(ManagedDeviceInfo device, FacetKind kind, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(device);
        return kind switch
        {
            FacetKind.Platform => DeviceKinds.PlatformName(device) is { Length: > 0 } name ? name : "Unknown",
            FacetKind.DeviceType => DeviceKinds.DisplayName(device.Kind),
            FacetKind.Category => OrNone(device.DeviceCategoryDisplayName),
            FacetKind.Model => OrNone(device.Model),
            FacetKind.Ownership => OrNone(device.ManagedDeviceOwnerType),
            FacetKind.Compliance => OrNone(device.ComplianceState),
            FacetKind.LastSync => SyncBucket(device.LastSyncDateTime, now),
            _ => NoneValue,
        };
    }

    public static string SyncBucket(DateTimeOffset? lastSync, DateTimeOffset now)
    {
        if (lastSync is null || lastSync.Value.Year < 2000)
        {
            return LastSyncBuckets[4];
        }

        var age = now - lastSync.Value;
        return age.TotalHours <= 24 ? LastSyncBuckets[0]
            : age.TotalDays <= 7 ? LastSyncBuckets[1]
            : age.TotalDays <= 30 ? LastSyncBuckets[2]
            : LastSyncBuckets[3];
    }

    public static IReadOnlyList<Facet> BuildFacets(IReadOnlyCollection<ManagedDeviceInfo> devices, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(devices);
        var facets = new List<Facet>();
        foreach (var kind in Enum.GetValues<FacetKind>())
        {
            var counts = devices
                .GroupBy(d => ValueOf(d, kind), StringComparer.OrdinalIgnoreCase)
                .Select(g => new FacetValue(g.Key, g.Count()));

            // Last check-in keeps its natural order; everything else is most-common first.
            var ordered = kind == FacetKind.LastSync
                ? counts.OrderBy(v => IndexOf(LastSyncBuckets, v.Value)).ToList()
                : counts.OrderByDescending(v => v.Count).ThenBy(v => v.Value, StringComparer.CurrentCultureIgnoreCase).ToList();

            if (ordered.Count > 0)
            {
                facets.Add(new Facet(kind, Title(kind), ordered));
            }
        }

        return facets;

        string ValueOf(ManagedDeviceInfo d, FacetKind k) => DeviceQuery.ValueOf(d, k, now);
    }

    /// <summary>
    /// Filters devices. Within a facet, any selected value matches (OR); across facets, all must match (AND).
    /// The search text matches device name, serial, user, UPN or model (case-insensitive).
    /// </summary>
    public static IReadOnlyList<ManagedDeviceInfo> Apply(
        IEnumerable<ManagedDeviceInfo> devices,
        string? searchText,
        IReadOnlyDictionary<FacetKind, IReadOnlySet<string>> selections,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(devices);
        ArgumentNullException.ThrowIfNull(selections);
        var terms = (searchText ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var active = selections.Where(s => s.Value.Count > 0).ToList();

        return devices.Where(d =>
                terms.All(t => Matches(d, t)) &&
                active.All(s => s.Value.Contains(ValueOf(d, s.Key, now))))
            .ToList();
    }

    private static bool Matches(ManagedDeviceInfo d, string term) =>
        Contains(d.DeviceName, term) || Contains(d.SerialNumber, term) || Contains(d.UserPrincipalName, term) ||
        Contains(d.UserDisplayName, term) || Contains(d.Model, term);

    private static bool Contains(string? value, string term) =>
        value is not null && value.Contains(term, StringComparison.OrdinalIgnoreCase);

    private static string OrNone(string? value) => string.IsNullOrWhiteSpace(value) ? NoneValue : value.Trim();

    private static int IndexOf(IReadOnlyList<string> list, string value)
    {
        for (var i = 0; i < list.Count; i++)
        {
            if (list[i] == value)
            {
                return i;
            }
        }

        return int.MaxValue;
    }
}
