// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

namespace GraphPilot.Core.Models;

/// <summary>An Intune managed device, limited to the properties GraphPilot needs.</summary>
public sealed record ManagedDeviceInfo
{
    public required string Id { get; init; }
    public string DeviceName { get; init; } = string.Empty;
    public string? SerialNumber { get; init; }
    public string? OperatingSystem { get; init; }
    public string? OsVersion { get; init; }
    public string? Manufacturer { get; init; }
    public string? Model { get; init; }
    public string? UserPrincipalName { get; init; }
    public string? UserDisplayName { get; init; }
    public string? DeviceCategoryDisplayName { get; init; }
    public string? ComplianceState { get; init; }
    public string? ManagedDeviceOwnerType { get; init; }
    public DateTimeOffset? LastSyncDateTime { get; init; }
    public DateTimeOffset? EnrolledDateTime { get; init; }
    public bool? IsSupervised { get; init; }
    public string? AzureAdDeviceId { get; init; }

    /// <summary>Normalised platform used for validation rules.</summary>
    public DevicePlatform Platform => DevicePlatformExtensions.FromOperatingSystem(OperatingSystem);

    /// <summary>Form factor (laptop, phone and so on), worked out from the model and OS names; for display only.</summary>
    public DeviceKind Kind => DeviceKinds.Of(this);
}

public sealed record DeviceCategory(string Id, string DisplayName, string? Description);

/// <summary>One entry of Intune's "device action status" for a device (Graph deviceActionResult).</summary>
public sealed record DeviceActionStatus(string ActionName, string ActionState, DateTimeOffset? StartDateTime, DateTimeOffset? LastUpdatedDateTime);

/// <summary>What Intune currently reports for a device, read again after an action to see whether it took effect.</summary>
public sealed record DeviceStatus(
    string Id,
    string? DeviceName,
    DateTimeOffset? LastSyncDateTime,
    string? DeviceCategoryDisplayName,
    IReadOnlyList<DeviceActionStatus> ActionResults);

public sealed record TenantInfo(string Id, string DisplayName, string? DefaultDomain);

public sealed record SignedInUser(string? Id, string DisplayName, string UserPrincipalName);

public enum DevicePlatform
{
    Unknown,
    Windows,
    MacOS,
    IOS,
    Android,
}

public static class DevicePlatformExtensions
{
    public static DevicePlatform FromOperatingSystem(string? operatingSystem)
    {
        if (string.IsNullOrWhiteSpace(operatingSystem))
        {
            return DevicePlatform.Unknown;
        }

        var os = operatingSystem.Trim();
        if (os.StartsWith("Windows", StringComparison.OrdinalIgnoreCase))
        {
            return DevicePlatform.Windows;
        }

        if (os.Equals("macOS", StringComparison.OrdinalIgnoreCase) || os.Equals("Mac OS", StringComparison.OrdinalIgnoreCase))
        {
            return DevicePlatform.MacOS;
        }

        if (os.Equals("iOS", StringComparison.OrdinalIgnoreCase) || os.Equals("iPadOS", StringComparison.OrdinalIgnoreCase))
        {
            return DevicePlatform.IOS;
        }

        return os.StartsWith("Android", StringComparison.OrdinalIgnoreCase) ? DevicePlatform.Android : DevicePlatform.Unknown;
    }

    public static string ToDisplayName(this DevicePlatform platform) => platform switch
    {
        DevicePlatform.Windows => "Windows",
        DevicePlatform.MacOS => "macOS",
        DevicePlatform.IOS => "iOS/iPadOS",
        DevicePlatform.Android => "Android",
        _ => "Unknown",
    };
}
