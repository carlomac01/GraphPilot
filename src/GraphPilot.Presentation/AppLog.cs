// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

using Microsoft.Extensions.Logging;

namespace GraphPilot.Presentation;

/// <summary>App-level log messages (source generated). Never log tokens or user principal names.</summary>
public static partial class AppLog
{
    [LoggerMessage(5001, LogLevel.Information, "Opened the demo tenant (synthetic data, no network calls).")]
    public static partial void DemoOpened(ILogger logger);

    [LoggerMessage(5002, LogLevel.Information, "Signed in to tenant {Tenant}.")]
    public static partial void SignedIn(ILogger logger, string tenant);

    [LoggerMessage(5003, LogLevel.Warning, "Connection failed with sign-in error code {Message}.")]
    public static partial void ConnectionFailed(ILogger logger, string message);

    [LoggerMessage(5004, LogLevel.Information, "Connection checks finished: {Overall}.")]
    public static partial void DiagnosticsFinished(ILogger logger, string overall);

    [LoggerMessage(5005, LogLevel.Information, "Loaded {Count} managed devices.")]
    public static partial void DevicesLoaded(ILogger logger, int count);

    [LoggerMessage(5006, LogLevel.Warning, "Loading devices failed: {Message}")]
    public static partial void DevicesLoadFailed(ILogger logger, string message);

    [LoggerMessage(5007, LogLevel.Information, "Saved {What} to a file chosen by the user.")]
    public static partial void FileSaved(ILogger logger, string what);

    [LoggerMessage(5008, LogLevel.Information, "Starting {Action} for {Count} device(s).")]
    public static partial void ActionStarted(ILogger logger, string action, int count);

    [LoggerMessage(5009, LogLevel.Error, "Unexpected error: {Message}")]
    public static partial void UnhandledError(ILogger logger, Exception exception, string message);

    [LoggerMessage(5011, LogLevel.Information, "Signed out.")]
    public static partial void SignedOut(ILogger logger);

    [LoggerMessage(5012, LogLevel.Information, "Created device category {Name} ({Id}).")]
    public static partial void CategoryCreated(ILogger logger, string name, string id);

    [LoggerMessage(5013, LogLevel.Information, "Renamed device category {Id} from {OldName} to {NewName}.")]
    public static partial void CategoryRenamed(ILogger logger, string id, string oldName, string newName);

    [LoggerMessage(5014, LogLevel.Information, "Deleted device category {Name} ({Id}).")]
    public static partial void CategoryDeleted(ILogger logger, string name, string id);

    [LoggerMessage(5015, LogLevel.Warning, "Device category change failed: {Message}")]
    public static partial void CategoryChangeFailed(ILogger logger, string message);

    [LoggerMessage(5016, LogLevel.Information, "Status check for {Action}: {Confirmed} confirmed, {Waiting} waiting, {Problems} with a problem.")]
    public static partial void StatusChecked(ILogger logger, string action, int confirmed, int waiting, int problems);
}
