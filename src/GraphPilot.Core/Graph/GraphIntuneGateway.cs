// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Serialization;
using GraphPilot.Core.Models;

namespace GraphPilot.Core.Graph;

/// <summary>Live Microsoft Graph implementation of <see cref="IIntuneGateway"/>.</summary>
public sealed class GraphIntuneGateway : IIntuneGateway
{
    /// <summary>Properties requested for each managed device (keeps payloads and data handled to a minimum).</summary>
    internal const string DeviceSelect =
        "id,deviceName,serialNumber,operatingSystem,osVersion,manufacturer,model,userPrincipalName,userDisplayName," +
        "deviceCategoryDisplayName,complianceState,managedDeviceOwnerType,lastSyncDateTime,enrolledDateTime,isSupervised,azureADDeviceId";

    private readonly GraphHttpClient _client;

    public GraphIntuneGateway(GraphHttpClient client)
    {
        _client = client ?? throw new ArgumentNullException(nameof(client));
    }

    public bool IsDemo => false;

    public async Task<TenantInfo> GetOrganizationAsync(CancellationToken cancellationToken)
    {
        var orgs = await _client.GetAsync<ValueList<OrganizationDto>>(
            "v1.0/organization?$select=id,displayName,verifiedDomains", [GraphScopes.UserRead], cancellationToken).ConfigureAwait(false);
        var org = orgs.Value?.FirstOrDefault() ?? throw new GraphRequestException("The tenant's organisation details were not returned.");
        var domain = org.VerifiedDomains?.FirstOrDefault(d => d.IsDefault)?.Name ?? org.VerifiedDomains?.FirstOrDefault()?.Name;
        return new TenantInfo(org.Id, org.DisplayName ?? "(unnamed tenant)", domain);
    }

    public async Task<SignedInUser> GetSignedInUserAsync(CancellationToken cancellationToken)
    {
        var me = await _client.GetAsync<UserDto>("v1.0/me?$select=id,displayName,userPrincipalName", [GraphScopes.UserRead], cancellationToken).ConfigureAwait(false);
        return new SignedInUser(me.Id, me.DisplayName ?? me.UserPrincipalName ?? "(unknown)", me.UserPrincipalName ?? string.Empty);
    }

    public async Task<int> ProbeManagedDevicesAsync(CancellationToken cancellationToken)
    {
        var page = await _client.GetAsync<ValueList<ManagedDeviceInfo>>(
            "v1.0/deviceManagement/managedDevices?$top=1&$select=id", GraphScopes.Read, cancellationToken).ConfigureAwait(false);
        return page.Value?.Count ?? 0;
    }

    public Task<IReadOnlyList<ManagedDeviceInfo>> ListManagedDevicesAsync(IProgress<int>? progress, CancellationToken cancellationToken) =>
        _client.GetAllPagesAsync<ManagedDeviceInfo>($"v1.0/deviceManagement/managedDevices?$select={DeviceSelect}", GraphScopes.Read, progress, cancellationToken);

    public async Task<IReadOnlyList<DeviceCategory>> ListDeviceCategoriesAsync(CancellationToken cancellationToken)
    {
        var items = await _client.GetAllPagesAsync<CategoryDto>("v1.0/deviceManagement/deviceCategories", GraphScopes.Read, null, cancellationToken).ConfigureAwait(false);
        return items
            .Where(c => !string.IsNullOrWhiteSpace(c.Id))
            .Select(c => new DeviceCategory(c.Id!, c.DisplayName ?? "(unnamed)", c.Description))
            .OrderBy(c => c.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    internal const string StatusSelect = "id,deviceName,lastSyncDateTime,deviceCategoryDisplayName";

    public async Task<DeviceStatus> GetDeviceStatusAsync(string managedDeviceId, CancellationToken cancellationToken)
    {
        var id = RequireId(managedDeviceId);
        StatusDto dto;
        try
        {
            dto = await _client.GetAsync<StatusDto>(
                $"v1.0/deviceManagement/managedDevices/{id}?$select={StatusSelect},deviceActionResults", GraphScopes.Read, cancellationToken).ConfigureAwait(false);
        }
        catch (GraphRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.BadRequest)
        {
            // If Graph refuses to select the action results, the core status (name, check-in, category) still answers the question.
            dto = await _client.GetAsync<StatusDto>(
                $"v1.0/deviceManagement/managedDevices/{id}?$select={StatusSelect}", GraphScopes.Read, cancellationToken).ConfigureAwait(false);
        }

        var actions = (dto.DeviceActionResults ?? [])
            .Where(a => !string.IsNullOrWhiteSpace(a.ActionName))
            .Select(a => new DeviceActionStatus(a.ActionName!, a.ActionState ?? "none", a.StartDateTime, a.LastUpdatedDateTime))
            .ToList();
        return new DeviceStatus(dto.Id ?? id, dto.DeviceName, dto.LastSyncDateTime, dto.DeviceCategoryDisplayName, actions);
    }

    public Task SyncDeviceAsync(string managedDeviceId, CancellationToken cancellationToken) =>
        _client.SendWithoutResultAsync(HttpMethod.Post, $"v1.0/deviceManagement/managedDevices/{RequireId(managedDeviceId)}/syncDevice", null, GraphScopes.PrivilegedOperations, cancellationToken);

    /// <remarks>setDeviceName is only available on the Graph beta endpoint.</remarks>
    public Task SetDeviceNameAsync(string managedDeviceId, string deviceName, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(deviceName);
        return _client.SendWithoutResultAsync(
            HttpMethod.Post,
            $"beta/deviceManagement/managedDevices/{RequireId(managedDeviceId)}/setDeviceName",
            new { deviceName },
            GraphScopes.PrivilegedOperations,
            cancellationToken);
    }

    public Task SetDeviceCategoryAsync(string managedDeviceId, string categoryId, CancellationToken cancellationToken)
    {
        var body = new Dictionary<string, string>
        {
            ["@odata.id"] = $"{GraphHttpClient.GraphRoot}v1.0/deviceManagement/deviceCategories/{RequireId(categoryId)}",
        };
        return _client.SendWithoutResultAsync(
            HttpMethod.Put,
            $"v1.0/deviceManagement/managedDevices/{RequireId(managedDeviceId)}/deviceCategory/$ref",
            body,
            GraphScopes.ReadWrite,
            cancellationToken);
    }

    /// <remarks>Not retried after a server error: the category might already exist, and a blind retry could create a duplicate.</remarks>
    public async Task<DeviceCategory> CreateDeviceCategoryAsync(string displayName, string? description, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
        var created = await _client.SendAsync<CategoryDto>(
            HttpMethod.Post, "v1.0/deviceManagement/deviceCategories", CategoryBody(displayName, description), GraphScopes.ReadWrite, cancellationToken, idempotent: false)
            .ConfigureAwait(false);
        return new DeviceCategory(RequireId(created.Id ?? string.Empty), created.DisplayName ?? displayName, created.Description);
    }

    public Task UpdateDeviceCategoryAsync(string categoryId, string displayName, string? description, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
        return _client.SendWithoutResultAsync(
            HttpMethod.Patch, $"v1.0/deviceManagement/deviceCategories/{RequireId(categoryId)}", CategoryBody(displayName, description), GraphScopes.ReadWrite, cancellationToken);
    }

    public Task DeleteDeviceCategoryAsync(string categoryId, CancellationToken cancellationToken) =>
        _client.SendWithoutResultAsync(HttpMethod.Delete, $"v1.0/deviceManagement/deviceCategories/{RequireId(categoryId)}", null, GraphScopes.ReadWrite, cancellationToken);

    private static Dictionary<string, string> CategoryBody(string displayName, string? description) => new()
    {
        ["@odata.type"] = "#microsoft.graph.deviceCategory",
        ["displayName"] = displayName.Trim(),
        ["description"] = description?.Trim() ?? string.Empty,
    };

    /// <summary>Graph object IDs are GUIDs; rejecting anything else prevents URL path injection.</summary>
    internal static string RequireId(string id) =>
        Guid.TryParse(id, out var guid) ? guid.ToString("D") : throw new ArgumentException($"'{id}' is not a valid Graph object ID.", nameof(id));

    private sealed record ValueList<T>([property: JsonPropertyName("value")] List<T>? Value);

    private sealed record OrganizationDto(string Id, string? DisplayName, List<VerifiedDomainDto>? VerifiedDomains);

    private sealed record VerifiedDomainDto(string? Name, bool IsDefault);

    private sealed record UserDto(string? Id, string? DisplayName, string? UserPrincipalName);

    private sealed record CategoryDto(string? Id, string? DisplayName, string? Description);

    private sealed record StatusDto(
        string? Id,
        string? DeviceName,
        DateTimeOffset? LastSyncDateTime,
        string? DeviceCategoryDisplayName,
        List<ActionResultDto>? DeviceActionResults);

    private sealed record ActionResultDto(string? ActionName, string? ActionState, DateTimeOffset? StartDateTime, DateTimeOffset? LastUpdatedDateTime);
}
