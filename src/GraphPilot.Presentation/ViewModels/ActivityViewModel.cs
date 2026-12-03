// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Specialized;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GraphPilot.Core;
using GraphPilot.Presentation.Services;

namespace GraphPilot.Presentation.ViewModels;

/// <summary>The Activity page: what GraphPilot has done this session.</summary>
public sealed partial class ActivityViewModel : ObservableObject
{
    private readonly IShellService _shell;

    public ActivityViewModel(ActivityLog log, AppPaths paths, IShellService shell)
    {
        Log = log;
        _shell = shell;
        LogsFolder = paths.LogsDirectory;
        log.Entries.CollectionChanged += OnEntriesChanged;
    }

    public ActivityLog Log { get; }

    public string LogsFolder { get; }

    public bool IsEmpty => Log.Entries.Count == 0;

    [RelayCommand]
    private void OpenLogsFolder()
    {
        Directory.CreateDirectory(LogsFolder);
        _shell.OpenFolder(LogsFolder);
    }

    private void OnEntriesChanged(object? sender, NotifyCollectionChangedEventArgs e) => OnPropertyChanged(nameof(IsEmpty));
}
