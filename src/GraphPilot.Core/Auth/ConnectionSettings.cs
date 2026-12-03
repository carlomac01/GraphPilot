// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;

namespace GraphPilot.Core.Auth;

/// <summary>
/// The tenant's own Microsoft Entra app registration used for delegated sign-in.
/// Neither value is a secret; GraphPilot never stores client secrets or certificates.
/// </summary>
public sealed partial record ConnectionSettings(string TenantId, string ClientId)
{
    /// <summary>Returns validation errors; empty when the settings are usable.</summary>
    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        if (!IsValidTenant(TenantId))
        {
            errors.Add("Tenant must be a directory (tenant) ID GUID or a domain such as contoso.onmicrosoft.com.");
        }

        if (!Guid.TryParse(ClientId?.Trim(), out var client) || client == Guid.Empty)
        {
            errors.Add("Application (client) ID must be the GUID shown on your app registration's Overview page.");
        }

        return errors;
    }

    public ConnectionSettings Normalised() => new(TenantId.Trim(), ClientId.Trim());

    public static bool IsValidTenant(string? tenant)
    {
        if (string.IsNullOrWhiteSpace(tenant))
        {
            return false;
        }

        var value = tenant.Trim();
        if (Guid.TryParse(value, out var id))
        {
            return id != Guid.Empty;
        }

        return value.Length <= 253 && DomainPattern().IsMatch(value);
    }

    [GeneratedRegex(@"^(?=.{1,253}$)([a-zA-Z0-9]([a-zA-Z0-9-]{0,61}[a-zA-Z0-9])?\.)+[a-zA-Z]{2,63}$", RegexOptions.CultureInvariant)]
    private static partial Regex DomainPattern();
}
