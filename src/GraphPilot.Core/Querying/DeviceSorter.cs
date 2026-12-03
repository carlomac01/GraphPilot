// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using GraphPilot.Core.Models;

namespace GraphPilot.Core.Querying;

/// <summary>A device property the device list can be sorted by.</summary>
public enum DeviceSortField
{
    Name,
    Serial,
    Model,
    Manufacturer,
    DeviceType,
    Platform,
    OsVersion,
    User,
    UserPrincipalName,
    Category,
    Compliance,
    Ownership,
    Supervised,
    LastCheckIn,
    Enrolled,
}

/// <summary>Sorts devices by any <see cref="DeviceSortField"/>.</summary>
/// <remarks>
/// Text is compared in natural order ("LT-2" before "LT-10"), ignoring case. Devices without a value (no serial, no
/// user, never checked in) always come last, whichever the direction. Ties are broken by device name, then by ID, so
/// the order is stable between reloads.
/// </remarks>
public static class DeviceSorter
{
    /// <summary>Check-ins before this are Intune's "never" placeholder (0001-01-01), not real dates.</summary>
    private static readonly DateTimeOffset NeverBefore = new(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public static IReadOnlyList<DeviceSortField> Fields { get; } = Enum.GetValues<DeviceSortField>();

    /// <summary>Column-style name of a field, for menus and accessible names.</summary>
    public static string DisplayName(DeviceSortField field) => field switch
    {
        DeviceSortField.Name => "Device name",
        DeviceSortField.Serial => "Serial number",
        DeviceSortField.Model => "Model",
        DeviceSortField.Manufacturer => "Manufacturer",
        DeviceSortField.DeviceType => "Device type",
        DeviceSortField.Platform => "Platform",
        DeviceSortField.OsVersion => "OS version",
        DeviceSortField.User => "Primary user",
        DeviceSortField.UserPrincipalName => "User principal name",
        DeviceSortField.Category => "Device category",
        DeviceSortField.Compliance => "Compliance",
        DeviceSortField.Ownership => "Ownership",
        DeviceSortField.Supervised => "Supervised",
        DeviceSortField.LastCheckIn => "Last check-in",
        DeviceSortField.Enrolled => "Enrolled",
        _ => field.ToString(),
    };

    public static bool IsDate(DeviceSortField field) => field is DeviceSortField.LastCheckIn or DeviceSortField.Enrolled;

    /// <summary>The direction a field starts in when first chosen: newest first for dates, A to Z otherwise.</summary>
    public static bool DefaultDescending(DeviceSortField field) => IsDate(field);

    /// <summary>Plain-language direction, for example "A to Z" or "newest first".</summary>
    public static string DirectionText(DeviceSortField field, bool descending) => IsDate(field)
        ? descending ? "newest first" : "oldest first"
        : field is DeviceSortField.OsVersion
            ? descending ? "highest first" : "lowest first"
            : descending ? "Z to A" : "A to Z";

    public static IReadOnlyList<ManagedDeviceInfo> Sort(IEnumerable<ManagedDeviceInfo> devices, DeviceSortField field, bool descending)
    {
        ArgumentNullException.ThrowIfNull(devices);
        var text = CreateTextComparer();
        var list = devices.ToList();

        IOrderedEnumerable<ManagedDeviceInfo> ordered;
        if (IsDate(field))
        {
            Func<ManagedDeviceInfo, DateTimeOffset?> date = field == DeviceSortField.LastCheckIn
                ? d => d.LastSyncDateTime
                : d => d.EnrolledDateTime;
            ordered = list.OrderBy(d => date(d) is not { } v || v < NeverBefore);
            ordered = descending
                ? ordered.ThenByDescending(d => date(d) ?? DateTimeOffset.MinValue)
                : ordered.ThenBy(d => date(d) ?? DateTimeOffset.MinValue);
        }
        else
        {
            // Blank values (null or only spaces) all count as "no value": last, and ordered among themselves by name.
            var key = TextKey(field);
            string Value(ManagedDeviceInfo d) => key(d) is { } v && !string.IsNullOrWhiteSpace(v) ? v.Trim() : string.Empty;
            ordered = list.OrderBy(d => Value(d).Length == 0);
            ordered = descending
                ? ordered.ThenByDescending(Value, text)
                : ordered.ThenBy(Value, text);
        }

        return [.. ordered.ThenBy(d => d.DeviceName, text).ThenBy(d => d.Id, StringComparer.Ordinal)];
    }

    private static Func<ManagedDeviceInfo, string?> TextKey(DeviceSortField field) => field switch
    {
        DeviceSortField.Serial => d => d.SerialNumber,
        DeviceSortField.Model => d => d.Model,
        DeviceSortField.Manufacturer => d => d.Manufacturer,
        DeviceSortField.DeviceType => d => d.Kind == DeviceKind.Unknown ? null : DeviceKinds.DisplayName(d.Kind),
        DeviceSortField.Platform => DeviceKinds.OsLabel,
        DeviceSortField.OsVersion => d => d.OsVersion,
        DeviceSortField.User => d => d.UserDisplayName,
        DeviceSortField.UserPrincipalName => d => d.UserPrincipalName,
        DeviceSortField.Category => d => d.DeviceCategoryDisplayName,
        DeviceSortField.Compliance => d => d.ComplianceState,
        DeviceSortField.Ownership => d => d.ManagedDeviceOwnerType,
        DeviceSortField.Supervised => d => d.IsSupervised switch { true => "Yes", false => "No", _ => null },
        _ => d => d.DeviceName,
    };

    /// <summary>Case-insensitive, culture-aware and natural: digit runs compare by value, so "10.0.9200" sorts before "10.0.26100".</summary>
    private static StringComparer CreateTextComparer() =>
        StringComparer.Create(CultureInfo.CurrentCulture, CompareOptions.IgnoreCase | CompareOptions.NumericOrdering);
}
