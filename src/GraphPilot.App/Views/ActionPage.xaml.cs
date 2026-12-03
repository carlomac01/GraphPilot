// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

using GraphPilot.App.Services;
using GraphPilot.Presentation.ViewModels;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;

namespace GraphPilot.App.Views;

/// <summary>
/// Configure, preview and carry out one bulk action. A new action gets a new view model; a task reopened from the
/// Tasks page brings its existing view model back, with results and status checks as they are now.
/// </summary>
public sealed partial class ActionPage : Page
{
    public ActionPage()
    {
        InitializeComponent();
        TableLayout.Fit(PreviewScroller, PreviewTable, minWidth: 720);
    }

    /// <summary>Set on navigation, before the page loads and its bindings start.</summary>
    public ActionViewModel ViewModel { get; private set; } = null!;

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnNavigatedTo(e);
        if (e.Parameter is ActionViewModel existing)
        {
            ViewModel = existing;
            SelectRoute();
            return;
        }

        ViewModel = App.GetService<ActionViewModel>();
        if (e.Parameter is ActionRequest request)
        {
            await ViewModel.LoadAsync(request.Kind, request.Devices);
            SelectRoute();
        }
    }

    private void SelectRoute() =>
        RouteSelector.SelectedItem = RouteSelector.Items[Math.Clamp(ViewModel.RouteIndex, 0, RouteSelector.Items.Count - 1)];

    private void OnRouteSelectionChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        var index = sender.Items.IndexOf(sender.SelectedItem);
        if (index >= 0 && ViewModel is not null)
        {
            ViewModel.RouteIndex = index;
        }
    }

    private void OnBackInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (ViewModel.GoBackCommand.CanExecute(null))
        {
            ViewModel.GoBackCommand.Execute(null);
        }

        args.Handled = true;
    }

    /// <summary>HyperlinkButton has no Flyout property, so its explanation is an attached flyout opened on click.</summary>
    private void OnShowAttachedFlyout(object sender, Microsoft.UI.Xaml.RoutedEventArgs e) =>
        Microsoft.UI.Xaml.Controls.Primitives.FlyoutBase.ShowAttachedFlyout((Microsoft.UI.Xaml.FrameworkElement)sender);
}
