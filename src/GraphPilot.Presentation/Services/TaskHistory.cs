// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GraphPilot.Presentation.ViewModels;

namespace GraphPilot.Presentation.Services;

/// <summary>
/// The actions run in this session (newest first), so their results and status checks can be reopened from the
/// Tasks page. Kept in memory only: nothing is written to disk, and the list empties when GraphPilot closes.
/// </summary>
public sealed partial class TaskHistory : ObservableObject
{
    public ObservableCollection<ActionViewModel> Tasks { get; } = [];

    /// <summary>Tasks still applying changes or checking status.</summary>
    public int ActiveCount => Tasks.Count(t => t.IsActive);

    public bool HasActive => ActiveCount > 0;

    /// <summary>Tasks still applying changes (closing the app would stop them).</summary>
    public IReadOnlyList<ActionViewModel> Running => Tasks.Where(t => t.IsRunning).ToList();

    public bool IsEmpty => Tasks.Count == 0;

    public bool HasFinished => Tasks.Any(t => !t.IsActive);

    public string SummaryText => Tasks.Count == 0
        ? "No tasks yet"
        : $"{Tasks.Count:N0} task(s) this session{(ActiveCount > 0 ? $" · {ActiveCount:N0} active" : string.Empty)}";

    /// <summary>Adds a task when it starts running. Adding the same task again does nothing.</summary>
    public void Add(ActionViewModel task)
    {
        ArgumentNullException.ThrowIfNull(task);
        if (Tasks.Contains(task))
        {
            return;
        }

        Tasks.Insert(0, task);
        task.PropertyChanged += OnTaskChanged;
        Refresh();
    }

    /// <summary>Removes a finished task (a task still applying changes can't be removed) and stops its checks.</summary>
    public bool Remove(ActionViewModel task)
    {
        ArgumentNullException.ThrowIfNull(task);
        if (task.IsRunning || !Tasks.Contains(task))
        {
            return false;
        }

        task.PropertyChanged -= OnTaskChanged;
        task.Detach();
        Tasks.Remove(task);
        Refresh();
        return true;
    }

    [RelayCommand(CanExecute = nameof(HasFinished))]
    private void ClearFinished()
    {
        foreach (var task in Tasks.Where(t => !t.IsActive).ToList())
        {
            Remove(task);
        }
    }

    private void OnTaskChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ActionViewModel.IsActive))
        {
            Refresh();
        }
    }

    private void Refresh()
    {
        OnPropertyChanged(nameof(ActiveCount));
        OnPropertyChanged(nameof(HasActive));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(HasFinished));
        OnPropertyChanged(nameof(SummaryText));
        ClearFinishedCommand.NotifyCanExecuteChanged();
    }
}
