// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

namespace GraphPilot.Core.Auth;

/// <summary>Sign-in or consent failed or was cancelled. The message is safe to show to the user.</summary>
public sealed class AuthenticationFailedException : Exception
{
    public AuthenticationFailedException()
    {
    }

    public AuthenticationFailedException(string message)
        : base(message)
    {
    }

    public AuthenticationFailedException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>MSAL / Entra error code, for example "access_denied" or "invalid_client".</summary>
    public string? ErrorCode { get; init; }
}
