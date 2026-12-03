// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Serialization;
using GraphPilot.Core.Auth;

namespace GraphPilot.Core.Settings;

public enum AppTheme
{
    System,
    Light,
    Dark,
}

/// <summary>How an action opens by default: the tab selected first on the action page.</summary>
public enum ActionRoute
{
    RunInApp,
    PowerShell,
    AdminCenter,
}

/// <summary>User preferences. Contains no secrets: tenant and client IDs are identifiers, not credentials.</summary>
public sealed record AppSettings
{
    public const int MinConcurrency = 1;
    public const int MaxConcurrency = 8;
    public const int DefaultConcurrency = 4;

    public AppTheme Theme { get; init; } = AppTheme.System;

    public string? TenantId { get; init; }

    public string? ClientId { get; init; }

    /// <summary>Microsoft Graph requests sent at the same time during a bulk action.</summary>
    public int Concurrency { get; init; } = DefaultConcurrency;

    public ActionRoute DefaultRoute { get; init; } = ActionRoute.RunInApp;

    /// <summary>The saved connection, when both IDs are present and valid.</summary>
    public ConnectionSettings? Connection =>
        TenantId is not null && ClientId is not null && new ConnectionSettings(TenantId, ClientId).Validate().Count == 0
            ? new ConnectionSettings(TenantId, ClientId)
            : null;

    /// <summary>Clamps values read from disk (an untrusted file) into their valid ranges.</summary>
    /// <remarks>
    /// The JSON source generator sets init-only properties that are missing from the file to 0, so a concurrency
    /// below the minimum means "not set" or invalid and falls back to the default rather than to the minimum.
    /// </remarks>
    public AppSettings Sanitised() => this with
    {
        Theme = Enum.IsDefined(Theme) ? Theme : AppTheme.System,
        DefaultRoute = Enum.IsDefined(DefaultRoute) ? DefaultRoute : ActionRoute.RunInApp,
        Concurrency = Concurrency < MinConcurrency ? DefaultConcurrency : Math.Min(Concurrency, MaxConcurrency),
        TenantId = TenantId is not null && ConnectionSettings.IsValidTenant(TenantId) ? TenantId.Trim() : null,
        ClientId = ClientId is not null && Guid.TryParse(ClientId, out var client) && client != Guid.Empty ? ClientId.Trim() : null,
    };
}

[JsonSourceGenerationOptions(WriteIndented = true, UseStringEnumConverter = true)]
[JsonSerializable(typeof(AppSettings))]
internal sealed partial class SettingsJsonContext : JsonSerializerContext;

public interface ISettingsStore
{
    AppSettings Current { get; }

    /// <summary>Saves the settings. Returns false if the file couldn't be written; <see cref="Current"/> is still updated.</summary>
    bool Save(AppSettings settings);
}

/// <summary>Stores <see cref="AppSettings"/> as JSON. The file is treated as untrusted input.</summary>
public sealed class SettingsStore : ISettingsStore
{
    private const int MaxFileBytes = 64 * 1024;
    private readonly string _path;
    private readonly object _gate = new();

    public SettingsStore(AppPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        _path = paths.SettingsFile;
        Current = Load(_path);
    }

    public AppSettings Current { get; private set; }

    public bool Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var clean = settings.Sanitised();
        lock (_gate)
        {
            Current = clean;
            var directory = Path.GetDirectoryName(_path)!;
            var temp = Path.Combine(directory, $"settings.{Path.GetRandomFileName()}.tmp");
            try
            {
                Directory.CreateDirectory(directory);
                File.WriteAllText(temp, JsonSerializer.Serialize(clean, SettingsJsonContext.Default.AppSettings));
                File.Move(temp, _path, overwrite: true);
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                TryDelete(temp);
                return false;
            }
        }
    }

    internal static AppSettings Load(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length > MaxFileBytes)
            {
                return new AppSettings();
            }

            return (JsonSerializer.Deserialize(File.ReadAllText(path), SettingsJsonContext.Default.AppSettings) ?? new AppSettings()).Sanitised();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            return new AppSettings();
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best effort.
        }
    }
}
