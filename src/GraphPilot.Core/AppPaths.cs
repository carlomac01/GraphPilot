// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

using System.Reflection;

namespace GraphPilot.Core;

/// <summary>
/// Per-user storage locations. Everything lives under %LOCALAPPDATA%\GraphPilot unless
/// <see cref="DataDirectoryVariable"/> points elsewhere (used by UI tests for an isolated data folder).
/// </summary>
public sealed class AppPaths
{
    public const string DataDirectoryVariable = "GRAPHPILOT_DATA_DIR";

    public AppPaths()
        : this(Environment.GetEnvironmentVariable(DataDirectoryVariable))
    {
    }

    public AppPaths(string? root)
    {
        Root = string.IsNullOrWhiteSpace(root)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GraphPilot")
            : Path.GetFullPath(root);
    }

    public string Root { get; }

    public string SettingsFile => Path.Combine(Root, "settings.json");

    public string LogsDirectory => Path.Combine(Root, "logs");

    public string TokenCacheDirectory => Path.Combine(Root, "auth");
}

/// <summary>Product name and version.</summary>
public static class AppInfo
{
    public const string ProductName = "GraphPilot";

    public static string Version { get; } =
        Assembly.GetEntryAssembly()?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0]
        ?? typeof(AppInfo).Assembly.GetName().Version?.ToString(3)
        ?? "0.0.0";
}
