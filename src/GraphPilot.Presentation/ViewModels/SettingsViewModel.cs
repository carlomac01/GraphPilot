// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GraphPilot.Core;
using GraphPilot.Core.Settings;
using GraphPilot.Presentation.Services;

namespace GraphPilot.Presentation.ViewModels;

/// <summary>State and commands for the Settings page.</summary>
public sealed partial class SettingsViewModel : ObservableObject
{
    /// <summary>Choices offered for "requests at the same time".</summary>
    public static readonly IReadOnlyList<int> ConcurrencyChoices = [1, 2, 4, 8];

    private readonly ISettingsStore _settings;
    private readonly IDialogService _dialogs;
    private readonly IShellService _shell;
    private readonly IThemeService _theme;
    private readonly ConnectionViewModel _connection;
    private readonly AppPaths _paths;
    private readonly bool _loading;

    public SettingsViewModel(
        ISettingsStore settings,
        IDialogService dialogs,
        IShellService shell,
        IThemeService theme,
        Session session,
        ConnectionViewModel connection,
        AppPaths paths)
    {
        _settings = settings;
        _dialogs = dialogs;
        _shell = shell;
        _theme = theme;
        Session = session;
        _connection = connection;
        _paths = paths;

        _loading = true;
        SelectedThemeIndex = (int)settings.Current.Theme;
        var concurrency = ConcurrencyChoices.ToList().IndexOf(settings.Current.Concurrency);
        ConcurrencyIndex = concurrency < 0 ? 2 : concurrency;
        DefaultRouteIndex = (int)settings.Current.DefaultRoute;
        _loading = false;
        Refresh();
    }

    public Session Session { get; }

    public static IReadOnlyList<string> ConcurrencyLabels { get; } =
        ["1 (gentlest)", "2", "4 (recommended)", "8 (fastest)"];

    public string LogsFolder => _paths.LogsDirectory;

    public string DataFolder => _paths.Root;

    [ObservableProperty]
    public partial int SelectedThemeIndex { get; set; }

    [ObservableProperty]
    public partial int ConcurrencyIndex { get; set; }

    [ObservableProperty]
    public partial int DefaultRouteIndex { get; set; }

    [ObservableProperty]
    public partial string SavedTenantText { get; private set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ForgetTenantCommand))]
    public partial bool HasSavedTenant { get; private set; }

    [ObservableProperty]
    public partial string SignInDataText { get; private set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus), nameof(StatusSeverity), nameof(StatusTitle), nameof(StatusText))]
    public partial StatusMessage? Status { get; private set; }

    public bool HasStatus => Status is not null;

    public StatusSeverity StatusSeverity => Status?.Severity ?? StatusSeverity.Informational;

    public string StatusTitle => Status?.Title ?? string.Empty;

    public string StatusText => Status?.Message ?? string.Empty;

    partial void OnSelectedThemeIndexChanged(int value)
    {
        var theme = Enum.IsDefined((AppTheme)value) ? (AppTheme)value : AppTheme.System;
        _theme.Apply(theme);
        Persist(_settings.Current with { Theme = theme });
    }

    partial void OnConcurrencyIndexChanged(int value)
    {
        if (value >= 0 && value < ConcurrencyChoices.Count)
        {
            Persist(_settings.Current with { Concurrency = ConcurrencyChoices[value] });
        }
    }

    partial void OnDefaultRouteIndexChanged(int value)
    {
        var route = Enum.IsDefined((ActionRoute)value) ? (ActionRoute)value : ActionRoute.RunInApp;
        Persist(_settings.Current with { DefaultRoute = route });
    }

    /// <summary>Re-reads saved values; called when the page is shown.</summary>
    public void Refresh()
    {
        var current = _settings.Current;
        HasSavedTenant = current.TenantId is not null || current.ClientId is not null;
        SavedTenantText = HasSavedTenant
            ? $"Tenant {current.TenantId ?? "(none)"} · App {current.ClientId ?? "(none)"}"
            : "No tenant details are saved.";
        var bytes = Session.TokenCacheSize;
        SignInDataText = bytes == 0
            ? "No sign-in data is stored."
            : string.Create(CultureInfo.CurrentCulture, $"A sign-in token cache ({Math.Max(1, bytes / 1024):N0} KB) is stored, encrypted for your Windows account.");
    }

    [RelayCommand(CanExecute = nameof(HasSavedTenant))]
    private async Task ForgetTenantAsync()
    {
        var confirmed = await _dialogs.ConfirmAsync(
            "Forget the saved tenant details?",
            "The directory (tenant) ID and application (client) ID are removed from this PC. You'll need to enter them again to connect. Your app registration isn't affected.",
            "Forget").ConfigureAwait(true);
        if (!confirmed)
        {
            return;
        }

        Persist(_settings.Current with { TenantId = null, ClientId = null });
        _connection.TenantId = string.Empty;
        _connection.ClientId = string.Empty;
        Status = new StatusMessage(StatusSeverity.Success, "Tenant details forgotten", "GraphPilot no longer remembers which tenant to connect to.");
        Refresh();
    }

    [RelayCommand]
    private async Task DeleteSignInDataAsync()
    {
        var confirmed = await _dialogs.ConfirmAsync(
            "Sign out and delete sign-in data?",
            "You'll be signed out and the encrypted token cache is deleted from this PC. You'll need to sign in again next time. Nothing in your tenant changes.",
            "Delete").ConfigureAwait(true);
        if (!confirmed)
        {
            return;
        }

        try
        {
            await Session.DeleteSignInDataAsync().ConfigureAwait(true);
            Status = new StatusMessage(StatusSeverity.Success, "Signed out", "Sign-in data was deleted from this PC.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Status = new StatusMessage(StatusSeverity.Error, "Sign-in data could not be deleted", ex.Message);
        }

        Refresh();
    }

    [RelayCommand]
    private void OpenLogsFolder()
    {
        Directory.CreateDirectory(_paths.LogsDirectory);
        _shell.OpenFolder(_paths.LogsDirectory);
    }

    [RelayCommand]
    private void OpenDataFolder()
    {
        Directory.CreateDirectory(_paths.Root);
        _shell.OpenFolder(_paths.Root);
    }

    [RelayCommand]
    private void DismissStatus() => Status = null;

    private void Persist(AppSettings settings)
    {
        if (_loading)
        {
            return;
        }

        if (!_settings.Save(settings))
        {
            Status = new StatusMessage(StatusSeverity.Warning, "Setting not saved", "The change applies now, but couldn't be written to disk, so it will be lost when GraphPilot closes.");
        }
    }
}
