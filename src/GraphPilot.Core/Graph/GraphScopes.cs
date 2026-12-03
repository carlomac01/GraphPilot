// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

namespace GraphPilot.Core.Graph;

/// <summary>
/// Delegated Microsoft Graph permissions used by GraphPilot. Read scopes are requested at sign-in;
/// write scopes are requested incrementally the first time an action needs them.
/// </summary>
public static class GraphScopes
{
    private const string Prefix = "https://graph.microsoft.com/";

    public const string UserRead = Prefix + "User.Read";
    public const string ManagedDevicesRead = Prefix + "DeviceManagementManagedDevices.Read.All";
    public const string ManagedDevicesReadWrite = Prefix + "DeviceManagementManagedDevices.ReadWrite.All";
    public const string ManagedDevicesPrivileged = Prefix + "DeviceManagementManagedDevices.PrivilegedOperations.All";

    /// <summary>Requested at sign-in: profile, tenant name and read-only Intune device data.</summary>
    public static readonly IReadOnlyList<string> SignIn = [UserRead, ManagedDevicesRead];

    public static readonly IReadOnlyList<string> Read = [ManagedDevicesRead];

    /// <summary>Sync and rename are Intune "privileged operations".</summary>
    public static readonly IReadOnlyList<string> PrivilegedOperations = [ManagedDevicesPrivileged];

    /// <summary>Changing a device's category writes to the managed device.</summary>
    public static readonly IReadOnlyList<string> ReadWrite = [ManagedDevicesReadWrite];

    /// <summary>Short permission name without the resource prefix, for display.</summary>
    public static string ShortName(string scope) =>
        scope.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase) ? scope[Prefix.Length..] : scope;

    public static bool IsGranted(IEnumerable<string> grantedScopes, string scope)
    {
        var shortName = ShortName(scope);
        return grantedScopes.Any(g => string.Equals(ShortName(g), shortName, StringComparison.OrdinalIgnoreCase));
    }
}
