// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

using GraphPilot.Presentation.ViewModels;
using Microsoft.UI.Xaml.Controls;

namespace GraphPilot.App.Views;

public sealed partial class AboutPage : Page
{
    public AboutPage()
    {
        ViewModel = App.GetService<AboutViewModel>();
        InitializeComponent();
    }

    public AboutViewModel ViewModel { get; }
}
