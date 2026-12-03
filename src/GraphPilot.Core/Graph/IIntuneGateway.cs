// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

using GraphPilot.Core.Models;

namespace GraphPilot.Core.Graph;

/// <summary>The Intune/Graph operations GraphPilot performs. Implemented by the live REST gateway and the demo tenant.</summary>
public interface IIntuneGateway
{
    /// <summary>True when backed by synthetic demo data rather than a real tenant.</summary>
    bool IsDemo { get; }

    Task<TenantInfo> GetOrganizationAsync(CancellationToken cancellationToken);

    Task<SignedInUser> GetSignedInUserAsync(CancellationToken cancellationToken);

    /// <summary>Reads at most one device to prove Intune device data is readable.</summary>
    Task<int> ProbeManagedDevicesAsync(CancellationToken cancellationToken);

    /// <summary>Loads all managed devices, reporting the running count.</summary>
    Task<IReadOnlyList<ManagedDeviceInfo>> ListManagedDevicesAsync(IProgress<int>? progress, CancellationToken cancellationToken);

    Task<IReadOnlyList<DeviceCategory>> ListDeviceCategoriesAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Reads what Intune currently reports for one device (name, last check-in, category, device action status),
    /// to check whether an earlier action has taken effect. Needs only the read permission.
    /// </summary>
    Task<DeviceStatus> GetDeviceStatusAsync(string managedDeviceId, CancellationToken cancellationToken);

    Task SyncDeviceAsync(string managedDeviceId, CancellationToken cancellationToken);

    Task SetDeviceNameAsync(string managedDeviceId, string deviceName, CancellationToken cancellationToken);

    Task SetDeviceCategoryAsync(string managedDeviceId, string categoryId, CancellationToken cancellationToken);

    Task<DeviceCategory> CreateDeviceCategoryAsync(string displayName, string? description, CancellationToken cancellationToken);

    /// <summary>Changes a category's name and description. Devices keep the category (they reference it by ID).</summary>
    Task UpdateDeviceCategoryAsync(string categoryId, string displayName, string? description, CancellationToken cancellationToken);

    /// <summary>Deletes a category. Intune shows its devices as unassigned afterwards.</summary>
    Task DeleteDeviceCategoryAsync(string categoryId, CancellationToken cancellationToken);
}
