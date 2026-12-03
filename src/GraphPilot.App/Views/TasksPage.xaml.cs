// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

using GraphPilot.Presentation.Services;
using Microsoft.UI.Xaml.Controls;

namespace GraphPilot.App.Views;

/// <summary>The actions run this session, each with a progress bar, state and a way back to its results.</summary>
public sealed partial class TasksPage : Page
{
    public TasksPage()
    {
        History = App.GetService<TaskHistory>();
        InitializeComponent();
    }

    public TaskHistory History { get; }
}
