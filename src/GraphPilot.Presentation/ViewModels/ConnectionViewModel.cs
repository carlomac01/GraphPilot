// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GraphPilot.Core.Auth;
using GraphPilot.Core.Diagnostics;
using GraphPilot.Core.Graph;
using GraphPilot.Core.Settings;
using GraphPilot.Presentation.Services;
using Microsoft.Extensions.Logging;

namespace GraphPilot.Presentation.ViewModels;

/// <summary>One row of the connection checklist.</summary>
public sealed record CheckRow(DiagnosticCheck Check)
{
    public string Name => Check.Name;

    public string Detail => Check.Detail;

    public string Remedy => Check.Remedy ?? string.Empty;

    public bool HasRemedy => !string.IsNullOrEmpty(Check.Remedy);

    public string Glyph => Check.Status switch
    {
        CheckStatus.Pass => "",
        CheckStatus.Warning => "",
        CheckStatus.Fail => "",
        _ => "",
    };

    public StatusSeverity Severity => Check.Status switch
    {
        CheckStatus.Pass => StatusSeverity.Success,
        CheckStatus.Warning => StatusSeverity.Warning,
        CheckStatus.Fail => StatusSeverity.Error,
        _ => StatusSeverity.Informational,
    };

    public override string ToString() => $"{Name}: {Check.Status}";
}

/// <summary>State and commands for the Connection page.</summary>
public sealed partial class ConnectionViewModel : ObservableObject
{
    public const string AppRegistrationsUrl = "https://entra.microsoft.com/#view/Microsoft_AAD_RegisteredApps/ApplicationsListBlade";
    public const string RedirectUri = "http://localhost";

    private readonly ISettingsStore _settings;
    private readonly IShellService _shell;
    private readonly IClipboardService _clipboard;
    private readonly INavigationService _navigation;
    private readonly ILogger<ConnectionViewModel> _logger;

    public ConnectionViewModel(
        Session session,
        ISettingsStore settings,
        IShellService shell,
        IClipboardService clipboard,
        INavigationService navigation,
        ILogger<ConnectionViewModel> logger)
    {
        Session = session;
        _settings = settings;
        _shell = shell;
        _clipboard = clipboard;
        _navigation = navigation;
        _logger = logger;
        TenantId = settings.Current.TenantId ?? string.Empty;
        ClientId = settings.Current.ClientId ?? string.Empty;
    }

    public Session Session { get; }

    public static IReadOnlyList<string> RequiredPermissions { get; } =
    [
        $"{GraphScopes.ShortName(GraphScopes.UserRead)}: your profile and tenant name",
        $"{GraphScopes.ShortName(GraphScopes.ManagedDevicesRead)}: list devices and categories",
        $"{GraphScopes.ShortName(GraphScopes.ManagedDevicesPrivileged)}: sync and rename (asked when first used)",
        $"{GraphScopes.ShortName(GraphScopes.ManagedDevicesReadWrite)}: change device category (asked when first used)",
    ];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SignInCommand))]
    public partial string TenantId { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SignInCommand))]
    public partial string ClientId { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError), nameof(ErrorText))]
    public partial string? ErrorMessage { get; set; }

    public bool HasError => ErrorMessage is not null;

    public string ErrorText => ErrorMessage ?? string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SignInCommand), nameof(UseDemoCommand), nameof(RunChecksCommand))]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial string BusyText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string BusyDetail { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasReport), nameof(OverallTitle), nameof(OverallDetail), nameof(OverallSeverity))]
    public partial DiagnosticReport? Report { get; set; }

    public ObservableCollection<CheckRow> Checks { get; } = [];

    public bool HasReport => Report is not null;

    public string OverallTitle => Report?.Overall switch
    {
        CheckStatus.Pass => Session.IsDemo ? "Demo tenant ready" : "GraphPilot is connected and working",
        CheckStatus.Warning => "Connected, with notes",
        CheckStatus.Fail => "Connected, but some checks failed",
        _ => string.Empty,
    };

    public string OverallDetail => Report?.Overall switch
    {
        CheckStatus.Pass when Session.IsDemo => "Everything here is synthetic. Actions change only in-memory demo data and nothing leaves this PC.",
        CheckStatus.Pass => "All read checks passed and action permissions are granted.",
        CheckStatus.Warning => "You can browse devices now. Action permissions are requested the first time you use them.",
        CheckStatus.Fail => "Review the failed checks below. Each one explains what to fix.",
        _ => string.Empty,
    };

    public StatusSeverity OverallSeverity => Report?.Overall switch
    {
        CheckStatus.Pass => StatusSeverity.Success,
        CheckStatus.Warning => StatusSeverity.Warning,
        CheckStatus.Fail => StatusSeverity.Error,
        _ => StatusSeverity.Informational,
    };

    private bool CanSignIn() => !IsBusy && !string.IsNullOrWhiteSpace(TenantId) && !string.IsNullOrWhiteSpace(ClientId);

    private bool IsIdle() => !IsBusy;

    private bool CanRunChecks() => !IsBusy && Session.IsConnected;

    [RelayCommand(CanExecute = nameof(CanSignIn), IncludeCancelCommand = true)]
    private async Task SignInAsync(CancellationToken cancellationToken)
    {
        ErrorMessage = null;
        var settings = new ConnectionSettings(TenantId, ClientId);
        var errors = settings.Validate();
        if (errors.Count > 0)
        {
            ErrorMessage = string.Join(Environment.NewLine, errors);
            return;
        }

        await RunBusyAsync("Waiting for you to sign in in your browser…", detail: "If the browser then says the page can't be reached, that's harmless: close the tab and come back here.", work: async () =>
        {
            try
            {
                await Session.ConnectAsync(settings, cancellationToken);
                var normalised = settings.Normalised();
                _settings.Save(_settings.Current with { TenantId = normalised.TenantId, ClientId = normalised.ClientId });
                await RunChecksCoreAsync(cancellationToken);
                AppLog.SignedIn(_logger, Session.TenantName ?? normalised.TenantId);
            }
            catch (AuthenticationFailedException ex)
            {
                ErrorMessage = ex.Message;
                AppLog.ConnectionFailed(_logger, ex.ErrorCode ?? "unknown");
            }
            catch (OperationCanceledException)
            {
                ErrorMessage = "Sign-in was cancelled.";
            }
            catch (ArgumentException ex)
            {
                ErrorMessage = ex.Message;
            }
        });
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task UseDemoAsync()
    {
        ErrorMessage = null;
        await RunBusyAsync("Opening the demo tenant…", async () =>
        {
            await Session.UseDemoAsync();
            AppLog.DemoOpened(_logger);
            await RunChecksCoreAsync(CancellationToken.None);
        });
    }

    [RelayCommand(CanExecute = nameof(CanRunChecks))]
    private Task RunChecksAsync() => RunBusyAsync("Running connection checks…", () => RunChecksCoreAsync(CancellationToken.None));

    [RelayCommand]
    private async Task DisconnectAsync()
    {
        await Session.DisconnectAsync();
        Report = null;
        Checks.Clear();
        RunChecksCommand.NotifyCanExecuteChanged();
        AppLog.SignedOut(_logger);
    }

    [RelayCommand]
    private void GoToDevices() => _navigation.ShowDevices();

    [RelayCommand]
    private void OpenAppRegistrations() => _shell.OpenUri(new Uri(AppRegistrationsUrl));

    [RelayCommand]
    private void CopyRedirectUri() => _clipboard.SetText(RedirectUri);

    private async Task RunChecksCoreAsync(CancellationToken cancellationToken)
    {
        if (Session.Gateway is not { } gateway)
        {
            return;
        }

        var report = await ConnectionDiagnostics.RunAsync(gateway, Session.GrantedScopes, cancellationToken: cancellationToken);
        var tenant = report.Checks.FirstOrDefault(c => c.Name == ConnectionDiagnostics.TenantCheck && c.Status == CheckStatus.Pass);
        if (tenant is not null)
        {
            Session.TenantName = tenant.Detail;
        }

        Checks.Clear();
        foreach (var check in report.Checks)
        {
            Checks.Add(new CheckRow(check));
        }

        Report = report;
        RunChecksCommand.NotifyCanExecuteChanged();
        AppLog.DiagnosticsFinished(_logger, report.Overall.ToString());
    }

    private async Task RunBusyAsync(string text, Func<Task> work, string detail = "")
    {
        IsBusy = true;
        BusyText = text;
        BusyDetail = detail;
        try
        {
            await work();
        }
        finally
        {
            IsBusy = false;
            BusyText = string.Empty;
            BusyDetail = string.Empty;
        }
    }
}
