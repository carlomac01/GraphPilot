// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

using Microsoft.Extensions.Logging;

namespace GraphPilot.Core;

/// <summary>
/// All Core log messages in one place. Messages never include access tokens, and avoid
/// user principal names: devices are identified by their Intune ID.
/// </summary>
internal static partial class Log
{
    [LoggerMessage(1001, LogLevel.Warning, "Network error calling Graph ({Message}); retrying in {Seconds}s.")]
    public static partial void GraphNetworkRetry(ILogger logger, string message, double seconds);

    [LoggerMessage(1002, LogLevel.Warning, "Graph returned {Status}; retrying in {Seconds}s (attempt {Attempt}/{Max}).")]
    public static partial void GraphTransientRetry(ILogger logger, int status, double seconds, int attempt, int max);

    [LoggerMessage(2001, LogLevel.Information, "Additional sign-in or consent required for {Scopes}.")]
    public static partial void ConsentRequired(ILogger logger, string scopes);

    [LoggerMessage(2002, LogLevel.Warning, "Sign-in failed with MSAL error {ErrorCode}.")]
    public static partial void SignInFailed(ILogger logger, string errorCode);

    [LoggerMessage(2003, LogLevel.Information, "Signed out and cleared cached tokens.")]
    public static partial void SignedOut(ILogger logger);

    [LoggerMessage(3001, LogLevel.Warning, "{Action} failed for device {DeviceId}: {Message} (request {RequestId})")]
    public static partial void ActionItemFailed(ILogger logger, string action, string deviceId, string message, string? requestId);

    [LoggerMessage(3002, LogLevel.Information, "{Action} cancelled after {Completed} of {Total} device(s).")]
    public static partial void ActionCancelled(ILogger logger, string action, int completed, int total);

    [LoggerMessage(3003, LogLevel.Information, "{Action} finished: {Succeeded} succeeded, {Failed} failed, {Skipped} skipped.")]
    public static partial void ActionFinished(ILogger logger, string action, int succeeded, int failed, int skipped);
}
