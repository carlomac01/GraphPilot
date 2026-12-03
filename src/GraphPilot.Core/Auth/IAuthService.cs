// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

namespace GraphPilot.Core.Auth;

/// <summary>Delegated sign-in to Microsoft Graph.</summary>
public interface IAuthService
{
    bool IsSignedIn { get; }

    /// <summary>The signed-in account's username (UPN), if any.</summary>
    string? AccountUserName { get; }

    /// <summary>Scopes present in the most recent access token.</summary>
    IReadOnlyCollection<string> GrantedScopes { get; }

    /// <summary>Signs in interactively in the system browser (or silently if a cached session exists).</summary>
    Task SignInAsync(ConnectionSettings settings, CancellationToken cancellationToken);

    /// <summary>
    /// Returns a token for the scopes, prompting the user (incremental consent) only if needed.
    /// </summary>
    Task<string> GetAccessTokenAsync(IReadOnlyList<string> scopes, CancellationToken cancellationToken);

    /// <summary>Signs out and removes cached tokens for the account.</summary>
    Task SignOutAsync();
}
