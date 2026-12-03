// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

using GraphPilot.App.Services;
using GraphPilot.Core;
using GraphPilot.Core.Auth;
using GraphPilot.Core.Settings;
using GraphPilot.Presentation;
using GraphPilot.Presentation.Services;
using GraphPilot.Presentation.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;

namespace GraphPilot.App;

/// <summary>Application entry point and composition root.</summary>
public partial class App : Application
{
    private ServiceProvider? _services;
    private ILogger? _logger;

    public App()
    {
        // Resolve XAML and asset resources from this app's own PRI file, wherever the process was started from.
        ResourceManagerRequested += (_, e) =>
        {
            var pri = Path.Combine(AppContext.BaseDirectory, "GraphPilot.pri");
            if (File.Exists(pri))
            {
                e.CustomResourceManager = new Microsoft.Windows.ApplicationModel.Resources.ResourceManager(pri);
            }
        };

        InitializeComponent();
        UnhandledException += OnXamlUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
    }

    public static new App Current => (App)Application.Current;

    public static T GetService<T>()
        where T : notnull => Current._services!.GetRequiredService<T>();

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        _services = ConfigureServices();
        _services.GetRequiredService<ActivityLog>().AttachToCurrentThread();
        _logger = _services.GetRequiredService<ILoggerFactory>().CreateLogger("GraphPilot");

        var window = _services.GetRequiredService<MainWindow>();
        _services.GetRequiredService<IThemeService>().Apply(_services.GetRequiredService<ISettingsStore>().Current.Theme);
        window.Activate();
    }

    private static ServiceProvider ConfigureServices()
    {
        var services = new ServiceCollection();
        var paths = new AppPaths();
        var activity = new ActivityLog();

        services.AddSingleton(paths);
        services.AddSingleton(activity);
        services.AddLogging(builder =>
        {
            builder.SetMinimumLevel(LogLevel.Information);
            builder.AddProvider(new AppLoggerProvider(activity, paths.LogsDirectory));
        });

        services.AddSingleton<ISettingsStore, SettingsStore>();
        services.AddSingleton(sp => new MsalAuthService(paths.TokenCacheDirectory, sp.GetRequiredService<ILogger<MsalAuthService>>()));
        services.AddSingleton<Session>();

        services.AddSingleton<WindowContext>();
        services.AddSingleton<IDialogService, DialogService>();
        services.AddSingleton<IShellService, ShellService>();
        services.AddSingleton<IClipboardService, ClipboardService>();
        services.AddSingleton<IThemeService, ThemeService>();
        services.AddSingleton<INavigationService, NavigationService>();

        services.AddSingleton<ConnectionViewModel>();
        services.AddSingleton<DevicesViewModel>();
        services.AddSingleton<TaskHistory>();
        services.AddSingleton<CategoriesViewModel>();
        services.AddSingleton<ActivityViewModel>();
        services.AddSingleton<SettingsViewModel>();
        services.AddSingleton<AboutViewModel>();
        services.AddTransient<ActionViewModel>();
        services.AddTransient<DocumentViewModel>();
        services.AddSingleton<MainWindow>();

        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
    }

    private void OnXamlUnhandledException(object sender, Microsoft.UI.Xaml.UnhandledExceptionEventArgs e)
    {
        if (_logger is not null)
        {
            AppLog.UnhandledError(_logger, e.Exception, e.Exception.Message);
        }

        // Keep the app alive for recoverable UI errors; the user is told and the details are in the log.
        e.Handled = true;
        _services?.GetService<WindowContext>()?.ShowFatalError(e.Exception);
    }

    private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        if (_logger is not null)
        {
            AppLog.UnhandledError(_logger, e.Exception, e.Exception.GetBaseException().Message);
        }

        e.SetObserved();
    }
}
