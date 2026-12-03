// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

using GraphPilot.Core.Graph;
using GraphPilot.Core.Models;

namespace GraphPilot.Core.Diagnostics;

public enum CheckStatus
{
    Pass,
    Warning,
    Fail,
    Skipped,
}

public sealed record DiagnosticCheck(string Name, CheckStatus Status, string Detail, string? Remedy = null);

public sealed record DiagnosticReport(IReadOnlyList<DiagnosticCheck> Checks, DateTimeOffset CompletedAt)
{
    public bool CanReadDevices => Checks.Any(c => c.Name == ConnectionDiagnostics.DeviceReadCheck && c.Status == CheckStatus.Pass);

    public CheckStatus Overall =>
        Checks.Any(c => c.Status == CheckStatus.Fail) ? CheckStatus.Fail
        : Checks.Any(c => c.Status == CheckStatus.Warning) ? CheckStatus.Warning
        : CheckStatus.Pass;
}

/// <summary>Runs read-only checks that prove GraphPilot can work with the connected tenant.</summary>
public static class ConnectionDiagnostics
{
    public const string TenantCheck = "Tenant reachable";
    public const string UserCheck = "Signed-in account";
    public const string DeviceReadCheck = "Intune devices readable";
    public const string CategoryReadCheck = "Device categories readable";
    public const string PrivilegedCheck = "Sync and rename permission";
    public const string ReadWriteCheck = "Change category permission";

    /// <summary>"Name (domain)", or just one of them when the tenant's display name is its domain.</summary>
    public static string DescribeTenant(TenantInfo tenant)
    {
        ArgumentNullException.ThrowIfNull(tenant);
        return string.IsNullOrWhiteSpace(tenant.DefaultDomain)
            || string.Equals(tenant.DisplayName, tenant.DefaultDomain, StringComparison.OrdinalIgnoreCase)
            ? tenant.DisplayName
            : $"{tenant.DisplayName} ({tenant.DefaultDomain})";
    }

    public static async Task<DiagnosticReport> RunAsync(
        IIntuneGateway gateway,
        IReadOnlyCollection<string> grantedScopes,
        TimeProvider? timeProvider = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(gateway);
        ArgumentNullException.ThrowIfNull(grantedScopes);
        var checks = new List<DiagnosticCheck>();

        checks.Add(await RunCheckAsync(TenantCheck, async () =>
        {
            var tenant = await gateway.GetOrganizationAsync(cancellationToken).ConfigureAwait(false);
            return DescribeTenant(tenant);
        }).ConfigureAwait(false));

        checks.Add(await RunCheckAsync(UserCheck, async () =>
        {
            var user = await gateway.GetSignedInUserAsync(cancellationToken).ConfigureAwait(false);
            return $"{user.DisplayName} <{user.UserPrincipalName}>";
        }).ConfigureAwait(false));

        checks.Add(await RunCheckAsync(DeviceReadCheck, async () =>
        {
            var count = await gateway.ProbeManagedDevicesAsync(cancellationToken).ConfigureAwait(false);
            return count == 0
                ? "Access works, but no managed devices were returned. The tenant may have no enrolled devices or your Intune role may be scoped."
                : "Managed device data can be read.";
        }, "Assign yourself an Intune role that can read devices (for example Read Only Operator), and make sure DeviceManagementManagedDevices.Read.All is consented on the app registration.").ConfigureAwait(false));

        checks.Add(await RunCheckAsync(CategoryReadCheck, async () =>
        {
            var categories = await gateway.ListDeviceCategoriesAsync(cancellationToken).ConfigureAwait(false);
            return categories.Count == 0 ? "No device categories are defined in this tenant." : $"{categories.Count} device categories found.";
        }).ConfigureAwait(false));

        checks.Add(ScopeCheck(gateway.IsDemo, grantedScopes, GraphScopes.ManagedDevicesPrivileged, PrivilegedCheck));
        checks.Add(ScopeCheck(gateway.IsDemo, grantedScopes, GraphScopes.ManagedDevicesReadWrite, ReadWriteCheck));

        return new DiagnosticReport(checks, (timeProvider ?? TimeProvider.System).GetUtcNow());
    }

    private static DiagnosticCheck ScopeCheck(bool isDemo, IReadOnlyCollection<string> grantedScopes, string scope, string name)
    {
        if (isDemo)
        {
            return new DiagnosticCheck(name, CheckStatus.Pass, "Demo tenant: all actions are simulated locally.");
        }

        return GraphScopes.IsGranted(grantedScopes, scope)
            ? new DiagnosticCheck(name, CheckStatus.Pass, $"{GraphScopes.ShortName(scope)} is granted.")
            : new DiagnosticCheck(
                name,
                CheckStatus.Warning,
                $"{GraphScopes.ShortName(scope)} has not been granted yet. You will be asked to consent the first time you run this kind of action.",
                "An administrator can grant consent in advance on the app registration's API permissions page.");
    }

    private static async Task<DiagnosticCheck> RunCheckAsync(string name, Func<Task<string>> check, string? forbiddenRemedy = null)
    {
        try
        {
            return new DiagnosticCheck(name, CheckStatus.Pass, await check().ConfigureAwait(false));
        }
        catch (GraphRequestException ex)
        {
            var remedy = ex.StatusCode == System.Net.HttpStatusCode.Forbidden && forbiddenRemedy is not null ? forbiddenRemedy : ex.Remedy;
            return new DiagnosticCheck(name, CheckStatus.Fail, ex.Message, remedy);
        }
        catch (HttpRequestException ex)
        {
            return new DiagnosticCheck(name, CheckStatus.Fail, $"Network error: {ex.Message}", "Check your internet connection, proxy and firewall settings.");
        }
    }
}
