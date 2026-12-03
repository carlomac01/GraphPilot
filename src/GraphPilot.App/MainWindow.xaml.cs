// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

// Window chrome (Mica, custom title bar, caption colours, sizing) follows CombPilot (same author, Apache-2.0).

using System.ComponentModel;
using GraphPilot.App.Services;
using GraphPilot.App.Views;
using GraphPilot.Presentation.Services;
using GraphPilot.Presentation.ViewModels;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Windows.Graphics;

namespace GraphPilot.App;

public sealed partial class MainWindow : Window
{
    public const string ConnectionTag = "connection";
    public const string DevicesTag = "devices";
    public const string CategoriesTag = "categories";
    public const string TasksTag = "tasks";
    public const string ActivityTag = "activity";
    public const string SettingsTag = "settings";
    public const string AboutTag = "about";

    private readonly Session _session;
    private readonly IDialogService _dialogs;
    private readonly TaskHistory _history;
    private bool _closeConfirmed;

    public MainWindow(WindowContext context, Session session, IDialogService dialogs, TaskHistory history)
    {
        ArgumentNullException.ThrowIfNull(context);
        _session = session;
        _dialogs = dialogs;
        _history = history;
        InitializeComponent();
        context.Attach(this);

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico"));
        SystemBackdrop = new MicaBackdrop();

        ConfigureSize();
        ((FrameworkElement)Content).ActualThemeChanged += (_, _) =>
        {
            UpdateTitleBarColors();
            UpdateStatus();
        };
        Activated += OnActivated;
        AppWindow.Closing += OnClosing;
        _session.PropertyChanged += OnSessionChanged;
        UpdateStatus();
        _history.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(TaskHistory.ActiveCount))
            {
                UpdateTasksBadge();
            }
        };

        Navigation.SelectedItem = ConnectionNavItem;
    }

    public void ShowDevices() => Navigation.SelectedItem = DevicesNavItem;

    /// <summary>Opens the action page for the selected devices; the Devices item stays selected.</summary>
    public void ShowAction(ActionRequest request)
    {
        if (!ReferenceEquals(Navigation.SelectedItem, DevicesNavItem))
        {
            Navigation.SelectedItem = DevicesNavItem;
        }

        ContentFrame.Navigate(typeof(ActionPage), request, new DrillInNavigationTransitionInfo());
    }

    /// <summary>Reopens a task (its results and status checks as they are now); the Tasks item stays selected.</summary>
    public void ShowTask(ActionViewModel task)
    {
        if (!ReferenceEquals(Navigation.SelectedItem, TasksNavItem))
        {
            Navigation.SelectedItem = TasksNavItem;
        }

        ContentFrame.Navigate(typeof(ActionPage), task, new DrillInNavigationTransitionInfo());
    }

    /// <summary>Shows a shipped document in the in-app viewer; the About item stays selected.</summary>
    public void ShowDocument(AppDocument document)
    {
        if (!ReferenceEquals(Navigation.SelectedItem, AboutNavItem))
        {
            Navigation.SelectedItem = AboutNavItem;
        }

        ContentFrame.Navigate(typeof(DocumentPage), document, new DrillInNavigationTransitionInfo());
    }

    public void GoBack()
    {
        if (ContentFrame.CanGoBack)
        {
            ContentFrame.GoBack();
        }
        else
        {
            ContentFrame.Navigate(PageFor(Navigation.SelectedItem as NavigationViewItem));
        }
    }

    /// <summary>Keeps the caption buttons legible in light, dark and high-contrast themes.</summary>
    public void UpdateTitleBarColors()
    {
        var titleBar = AppWindow.TitleBar;
        var dark = ((FrameworkElement)Content).ActualTheme == ElementTheme.Dark;
        titleBar.ButtonBackgroundColor = Colors.Transparent;
        titleBar.ButtonInactiveBackgroundColor = Colors.Transparent;
        titleBar.ButtonForegroundColor = dark ? Colors.White : Colors.Black;
        titleBar.ButtonHoverForegroundColor = dark ? Colors.White : Colors.Black;
        titleBar.ButtonHoverBackgroundColor = dark ? Windows.UI.Color.FromArgb(0x15, 0xFF, 0xFF, 0xFF) : Windows.UI.Color.FromArgb(0x0F, 0x00, 0x00, 0x00);
        titleBar.ButtonPressedBackgroundColor = dark ? Windows.UI.Color.FromArgb(0x0B, 0xFF, 0xFF, 0xFF) : Windows.UI.Color.FromArgb(0x0A, 0x00, 0x00, 0x00);
        titleBar.ButtonInactiveForegroundColor = dark ? Windows.UI.Color.FromArgb(0x87, 0xFF, 0xFF, 0xFF) : Windows.UI.Color.FromArgb(0x72, 0x00, 0x00, 0x00);
    }

    private static Type PageFor(NavigationViewItem? item) => (item?.Tag as string) switch
    {
        DevicesTag => typeof(DevicesPage),
        CategoriesTag => typeof(CategoriesPage),
        TasksTag => typeof(TasksPage),
        ActivityTag => typeof(ActivityPage),
        AboutTag => typeof(AboutPage),
        _ => typeof(ConnectionPage),
    };

    /// <summary>Clicking the selected item while on a drill-in page returns to that item's page.</summary>
    private void OnNavigationItemInvoked(NavigationView sender, NavigationViewItemInvokedEventArgs args)
    {
        var current = ContentFrame.CurrentSourcePageType;
        if (args.InvokedItemContainer is NavigationViewItem { Tag: DevicesTag } && current == typeof(ActionPage))
        {
            ContentFrame.Navigate(typeof(DevicesPage), null, new EntranceNavigationTransitionInfo());
        }
        else if (args.InvokedItemContainer is NavigationViewItem { Tag: TasksTag } && current == typeof(ActionPage))
        {
            ContentFrame.Navigate(typeof(TasksPage), null, new EntranceNavigationTransitionInfo());
        }
        else if (args.InvokedItemContainer is NavigationViewItem { Tag: AboutTag } && current == typeof(DocumentPage))
        {
            ContentFrame.Navigate(typeof(AboutPage), null, new EntranceNavigationTransitionInfo());
        }
    }

    /// <summary>In a narrow window the pane collapses to a floating menu button; keep page titles clear of it.</summary>
    private void OnNavigationDisplayModeChanged(NavigationView sender, NavigationViewDisplayModeChangedEventArgs args) =>
        ContentFrame.Margin = args.DisplayMode == NavigationViewDisplayMode.Minimal ? new Thickness(0, 40, 0, 0) : new Thickness(0);

    private void OnNavigationSelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        var pageType = args.IsSettingsSelected ? typeof(SettingsPage) : PageFor(args.SelectedItemContainer as NavigationViewItem);
        if (ContentFrame.CurrentSourcePageType != pageType)
        {
            ContentFrame.Navigate(pageType, null, new EntranceNavigationTransitionInfo());
        }
    }

    private void OnSessionChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(Session.StatusText) or nameof(Session.State))
        {
            UpdateStatus();
        }
    }

    private void UpdateStatus()
    {
        StatusText.Text = _session.StatusText;
        var key = _session.State switch
        {
            ConnectionState.Connected => "SystemFillColorSuccessBrush",
            ConnectionState.Demo => "AccentFillColorDefaultBrush",
            ConnectionState.Connecting => "SystemFillColorCautionBrush",
            _ => "TextFillColorTertiaryBrush",
        };
        if (Application.Current.Resources.TryGetValue(key, out var brush) && brush is Brush b)
        {
            StatusDot.Fill = b;
        }
    }

    private void ConfigureSize()
    {
        var scale = GetScale();
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.PreferredMinimumWidth = (int)(640 * scale);
            presenter.PreferredMinimumHeight = (int)(560 * scale);
        }

        var workArea = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        var width = Math.Min((int)(1360 * scale), workArea.Width);
        var height = Math.Min((int)(880 * scale), workArea.Height);
        AppWindow.MoveAndResize(new RectInt32(
            workArea.X + ((workArea.Width - width) / 2),
            workArea.Y + ((workArea.Height - height) / 2),
            width,
            height));
    }

    private double GetScale()
    {
        var dpi = NativeMethods.GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this));
        return dpi == 0 ? 1.0 : dpi / 96.0;
    }

    private void OnActivated(object sender, WindowActivatedEventArgs args)
    {
        var inactive = args.WindowActivationState == WindowActivationState.Deactivated;
        // Dim rather than recolour: the XAML theme brush keeps the text correct when the theme changes.
        AppTitleText.Opacity = inactive ? 0.55 : 1.0;
        if (!inactive)
        {
            UpdateTitleBarColors();
        }
    }

    /// <summary>The Tasks item shows how many tasks are still applying changes or checking status.</summary>
    private void UpdateTasksBadge()
    {
        var count = _history.ActiveCount;
        TasksNavItem.InfoBadge = count > 0 ? new InfoBadge { Value = count } : null;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(TasksNavItem, count > 0 ? $"Tasks, {count} active" : "Tasks");
    }

    /// <summary>Never abandon a bulk run silently: ask first, and stop every running task before closing.</summary>
    private async void OnClosing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        var running = _history.Running;
        if (_closeConfirmed || running.Count == 0)
        {
            return;
        }

        args.Cancel = true;
        if (await _dialogs.ConfirmAsync(
                "Stop and close GraphPilot?",
                $"{running.Count} task(s) are still applying changes. Devices already changed stay changed; the rest are not changed.",
                "Stop and close",
                "Keep working"))
        {
            foreach (var task in running)
            {
                task.RunCancelCommand.Execute(null);
            }

            _closeConfirmed = true;
            for (var i = 0; i < 50 && running.Any(t => t.IsRunning); i++)
            {
                await Task.Delay(100);
            }

            Close();
        }
    }

    private static partial class NativeMethods
    {
        [System.Runtime.InteropServices.LibraryImport("user32.dll")]
        [System.Runtime.InteropServices.DefaultDllImportSearchPaths(System.Runtime.InteropServices.DllImportSearchPath.System32)]
        public static partial uint GetDpiForWindow(nint hwnd);
    }
}
