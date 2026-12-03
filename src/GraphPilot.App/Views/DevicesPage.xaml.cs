// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

using System.ComponentModel;
using GraphPilot.Presentation.ViewModels;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace GraphPilot.App.Views;

public sealed partial class DevicesPage : Page
{
    public DevicesPage()
    {
        ViewModel = App.GetService<DevicesViewModel>();
        InitializeComponent();
        TableLayout.Fit(TableScroller, DeviceTable, minWidth: 720);
        ViewModel.PropertyChanged += OnViewModelChanged;
    }

    public DevicesViewModel ViewModel { get; }

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        await ViewModel.EnsureCurrentAsync();
    }

    private void OnDeviceSelectionChanged(object sender, SelectionChangedEventArgs e) =>
        ViewModel.CurrentRow = DeviceList.SelectedItem as DeviceRowViewModel;

    /// <summary>Closing the details pane clears the list selection so the same row can be opened again.</summary>
    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DevicesViewModel.CurrentRow) && ViewModel.CurrentRow is null && DeviceList.SelectedItem is not null)
        {
            DeviceList.SelectedItem = null;
        }
    }
}
