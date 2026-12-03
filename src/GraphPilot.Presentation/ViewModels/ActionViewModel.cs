// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GraphPilot.Core;
using GraphPilot.Core.Actions;
using GraphPilot.Core.Auth;
using GraphPilot.Core.Export;
using GraphPilot.Core.Graph;
using GraphPilot.Core.Models;
using GraphPilot.Core.Settings;
using GraphPilot.Presentation.Services;
using Microsoft.Extensions.Logging;

namespace GraphPilot.Presentation.ViewModels;

public sealed record PlanRow(PlanItem Item)
{
    public string DeviceName => Item.Device.DeviceName;

    /// <summary>Segoe Fluent Icons glyph for the kind of device (laptop, phone and so on).</summary>
    public string DeviceGlyph => DeviceGlyphs.For(Item.Device.Kind);

    /// <summary>For example "Laptop · Windows 11", the device symbol's tooltip.</summary>
    public string DeviceKindText => DeviceKindDescription(Item.Device);

    internal static string DeviceKindDescription(ManagedDeviceInfo device) =>
        DeviceKinds.OsLabel(device) is { Length: > 0 } os ? $"{DeviceKinds.DisplayName(device.Kind)} · {os}" : DeviceKinds.DisplayName(device.Kind);

    public string Current => Item.CurrentValue;

    public string Proposed => Item.ProposedValue;

    public string Note => Item.Note ?? string.Empty;

    public string StatusText => Item.Status switch
    {
        PlanItemStatus.WillChange => "Will change",
        PlanItemStatus.Skip => "No change",
        _ => "Blocked",
    };

    public string Glyph => Item.Status switch
    {
        PlanItemStatus.WillChange => "",
        PlanItemStatus.Skip => "",
        _ => "",
    };

    public StatusSeverity Severity => Item.Status switch
    {
        PlanItemStatus.WillChange => StatusSeverity.Success,
        PlanItemStatus.Skip => StatusSeverity.Informational,
        _ => StatusSeverity.Error,
    };

    public override string ToString() => $"{DeviceName}: {StatusText}";
}

/// <summary>One device's result, plus what Intune reports now once Check status has run.</summary>
public sealed partial class ResultRow(ItemResult result, string proposedValue) : ObservableObject
{
    public ItemResult Result { get; } = result;

    /// <summary>The intended new value (new name or category), used to check whether Intune shows it yet.</summary>
    public string ProposedValue { get; } = proposedValue;

    public string DeviceName => Result.Device.DeviceName;

    public string DeviceGlyph => DeviceGlyphs.For(Result.Device.Kind);

    public string DeviceKindText => PlanRow.DeviceKindDescription(Result.Device);

    public string OutcomeText => Result.Outcome.ToString();

    public string Message => Result.Message;

    public string Glyph => Result.Outcome switch
    {
        ItemOutcome.Succeeded => "",
        ItemOutcome.Failed => "",
        ItemOutcome.Cancelled => "",
        _ => "",
    };

    public StatusSeverity Severity => Result.Outcome switch
    {
        ItemOutcome.Succeeded => StatusSeverity.Success,
        ItemOutcome.Failed => StatusSeverity.Error,
        ItemOutcome.Cancelled => StatusSeverity.Warning,
        _ => StatusSeverity.Informational,
    };

    /// <summary>Only requests Intune accepted can be checked.</summary>
    public bool CanVerify => Result.Outcome == ItemOutcome.Succeeded && Result.RequestedAt is not null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusNowText), nameof(StatusNowDetail), nameof(StatusNowSeverity), nameof(StatusNowGlyph), nameof(HasStatusDetail))]
    public partial VerifyResult? Verification { get; set; }

    public string StatusNowText => Verification?.Summary ?? (CanVerify ? "Not checked yet" : "Not applicable");

    public string StatusNowDetail => Verification?.Detail ?? string.Empty;

    public bool HasStatusDetail => StatusNowDetail.Length > 0;

    public StatusSeverity StatusNowSeverity => Verification?.State switch
    {
        VerifyState.Confirmed => StatusSeverity.Success,
        VerifyState.Waiting => StatusSeverity.Warning,
        VerifyState.Failed or VerifyState.NotFound or VerifyState.Error => StatusSeverity.Error,
        _ => StatusSeverity.Informational,
    };

    public string StatusNowGlyph => Verification?.State switch
    {
        VerifyState.Confirmed => "",
        VerifyState.Waiting => "",
        VerifyState.Failed => "",
        VerifyState.NotFound or VerifyState.Error => "",
        _ => "",
    };

    public override string ToString() => $"{DeviceName}: {OutcomeText}, {StatusNowText}";
}

/// <summary>One bulk action: configure, preview the plan, then choose how to carry it out.</summary>
public sealed partial class ActionViewModel : ObservableObject
{
    private readonly Session _session;
    private readonly IDialogService _dialogs;
    private readonly IClipboardService _clipboard;
    private readonly IShellService _shell;
    private readonly INavigationService _navigation;
    private readonly ISettingsStore _settings;
    private readonly TaskHistory _history;
    private readonly ILogger _logger;
    private IReadOnlyList<ManagedDeviceInfo> _devices = [];
    private bool _wasDemo;
    private string? _runTenantKey;
    private bool _watchingSession;

    public ActionViewModel(
        Session session,
        IDialogService dialogs,
        IClipboardService clipboard,
        IShellService shell,
        INavigationService navigation,
        ISettingsStore settings,
        TaskHistory history,
        ILogger<ActionViewModel> logger)
    {
        _session = session;
        _dialogs = dialogs;
        _clipboard = clipboard;
        _shell = shell;
        _navigation = navigation;
        _settings = settings;
        _history = history;
        _logger = logger;
        TemplateText = string.Empty;
        MappingText = string.Empty;
    }

    public BulkActionKind Kind { get; private set; }

    public string Title => ActionPlan.Title(Kind);

    public string Subtitle => $"{_devices.Count:N0} selected device(s){(_wasDemo ? " · demo tenant" : string.Empty)}";

    public bool IsSync => Kind == BulkActionKind.Sync;

    public bool IsRename => Kind == BulkActionKind.Rename;

    public bool IsCategory => Kind == BulkActionKind.SetCategory;

    public bool IsDemo => _session.IsDemo;

    public string PermissionText => string.Join(", ", ActionPlan.RequiredScopes(Kind).Select(GraphScopes.ShortName));

    public string ConcurrencyText => $"Sends up to {_settings.Current.Concurrency} request(s) at a time. Change this in Settings.";

    public static string TokenHelp =>
        "{serial} full serial · {serial:-6} last 6 · {serial:4+} skip first 4 · {serial:6} first 6 · {user} UPN before @ · {seq:3} 001, 002…";

    /// <summary>Prepares the page for a new action. Called by the view on navigation.</summary>
    public async Task LoadAsync(BulkActionKind kind, IReadOnlyList<ManagedDeviceInfo> devices)
    {
        ArgumentNullException.ThrowIfNull(devices);
        Kind = kind;
        _devices = devices;
        _wasDemo = _session.IsDemo;
        TenantLabel = _session.IsDemo ? "Demo tenant" : _session.TenantName ?? "Your tenant";
        StopChecking();
        ShowOnlyUnconfirmed = false;
        CheckSummary = string.Empty;
        CheckError = null;
        AutoCheckNote = string.Empty;
        Results = null;
        RunError = null;
        RunStatus = string.Empty;
        ProgressValue = 0;
        Categories = [];
        SelectedCategory = null;
        UseMapping = false;
        MappingText = string.Empty;
        RouteIndex = (int)_settings.Current.DefaultRoute;
        OnPropertyChanged(string.Empty);
        TemplateText = SuggestTemplate(devices);
        RebuildPlan();

        if (IsCategory && _session.Gateway is { } gateway)
        {
            IsLoadingCategories = true;
            try
            {
                Categories = await gateway.ListDeviceCategoriesAsync(CancellationToken.None);
                ConfigError = Categories.Count == 0 ? "No device categories exist in this tenant yet. Choose New category to create one." : null;
            }
            catch (GraphRequestException ex)
            {
                ConfigError = $"Couldn't load device categories. {ex.Remedy}";
            }
            finally
            {
                IsLoadingCategories = false;
            }
        }
    }

    // ---- Configuration ----

    [ObservableProperty]
    public partial bool UseMapping { get; set; }

    [ObservableProperty]
    public partial string TemplateText { get; set; }

    [ObservableProperty]
    public partial string MappingText { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasConfigError), nameof(ConfigErrorText))]
    public partial string? ConfigError { get; set; }

    public bool HasConfigError => ConfigError is not null;

    public string ConfigErrorText => ConfigError ?? string.Empty;

    [ObservableProperty]
    public partial IReadOnlyList<DeviceCategory> Categories { get; private set; } = [];

    [ObservableProperty]
    public partial DeviceCategory? SelectedCategory { get; set; }

    [ObservableProperty]
    public partial bool IsLoadingCategories { get; set; }

    /// <summary>0 = run in app, 1 = PowerShell, 2 = admin center.</summary>
    [ObservableProperty]
    public partial int RouteIndex { get; set; }

    /// <summary>0 = naming template, 1 = serial/name list (index form for RadioButtons).</summary>
    public int RenameModeIndex
    {
        get => UseMapping ? 1 : 0;
        set => UseMapping = value == 1;
    }

    /// <summary>Index into <see cref="Categories"/> (index form for ComboBox binding).</summary>
    public int SelectedCategoryIndex
    {
        get => SelectedCategory is null ? -1 : Categories.ToList().IndexOf(SelectedCategory);
        set => SelectedCategory = value >= 0 && value < Categories.Count ? Categories[value] : null;
    }

    partial void OnUseMappingChanged(bool value)
    {
        OnPropertyChanged(nameof(RenameModeIndex));
        RebuildPlan();
    }

    partial void OnTemplateTextChanged(string value) => RebuildPlan();

    partial void OnMappingTextChanged(string value) => RebuildPlan();

    partial void OnSelectedCategoryChanged(DeviceCategory? value)
    {
        OnPropertyChanged(nameof(SelectedCategoryIndex));
        RebuildPlan();
    }

    /// <summary>Creates a category without leaving the action, then selects it.</summary>
    [RelayCommand]
    private async Task NewCategoryAsync()
    {
        if (!CanEdit || _session.Gateway is not { } gateway)
        {
            return;
        }

        var values = await _dialogs.PromptAsync(CategoryPrompts.Create(Categories)).ConfigureAwait(true);
        if (values is null)
        {
            return;
        }

        IsLoadingCategories = true;
        try
        {
            await _session.EnsureScopesAsync(GraphScopes.ReadWrite, CancellationToken.None).ConfigureAwait(true);
            var created = await gateway.CreateDeviceCategoryAsync(values[0].Trim(), string.IsNullOrWhiteSpace(values[1]) ? null : values[1].Trim(), CancellationToken.None).ConfigureAwait(true);
            AppLog.CategoryCreated(_logger, created.DisplayName, created.Id);
            _session.MarkDataChanged();
            Categories = await gateway.ListDeviceCategoriesAsync(CancellationToken.None).ConfigureAwait(true);
            ConfigError = null;
            SelectedCategory = Categories.FirstOrDefault(c => c.Id == created.Id) ?? created;
        }
        catch (GraphRequestException ex)
        {
            ConfigError = $"Couldn't create the category. {ex.Message} {ex.Remedy}";
            AppLog.CategoryChangeFailed(_logger, ex.Message);
        }
        catch (AuthenticationFailedException ex)
        {
            ConfigError = $"Couldn't create the category. {ex.Message}";
            AppLog.CategoryChangeFailed(_logger, ex.Message);
        }
        finally
        {
            IsLoadingCategories = false;
        }
    }

    // ---- Plan ----

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PlanSummary), nameof(HasChanges), nameof(CanEdit))]
    [NotifyCanExecuteChangedFor(nameof(RunCommand), nameof(CopyScriptCommand), nameof(SaveScriptCommand))]
    public partial ActionPlan? Plan { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<PlanRow> PlanRows { get; private set; } = [];

    [ObservableProperty]
    public partial string ScriptText { get; private set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasGuidance), nameof(GuidanceHeadline), nameof(GuidanceSteps), nameof(GuidanceLimits), nameof(RecommendGraphRoute))]
    public partial ManualGuidance? Guidance { get; private set; }

    public bool HasGuidance => Guidance is not null;

    public string GuidanceHeadline => Guidance?.Headline ?? string.Empty;

    public IReadOnlyList<string> GuidanceSteps => Guidance?.Steps.Select((s, i) => $"{i + 1}. {s}").ToList() ?? [];

    public IReadOnlyList<string> GuidanceLimits => Guidance?.Limitations ?? [];

    public bool RecommendGraphRoute => Guidance?.RecommendGraphRoute == true;

    public bool HasChanges => Plan?.ChangeCount > 0;

    public string PlanSummary => Plan is null ? "Nothing to preview yet."
        : $"{Plan.ChangeCount:N0} will change · {Plan.SkipCount:N0} no change needed · {Plan.BlockedCount:N0} blocked";

    // ---- Run ----

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RunCommand))]
    public partial bool IsConfirmed { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanEdit), nameof(IsNotRunning), nameof(IsActive))]
    [NotifyCanExecuteChangedFor(nameof(RunCommand), nameof(RemoveTaskCommand))]
    public partial bool IsRunning { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanEdit), nameof(HasRun), nameof(ResultRows), nameof(HasVerifiable), nameof(CanCheckStatus))]
    [NotifyCanExecuteChangedFor(nameof(RunCommand), nameof(ExportResultsCommand), nameof(CheckStatusCommand))]
    public partial IReadOnlyList<ResultRow>? Results { get; private set; }

    /// <summary>The rows shown: all results, or only those not confirmed yet when that filter is on.</summary>
    public IReadOnlyList<ResultRow> ResultRows => Results is null ? []
        : ShowOnlyUnconfirmed ? Results.Where(r => r.Verification?.State != VerifyState.Confirmed).ToList()
        : Results;

    /// <summary>Hides devices whose change is confirmed, so the ones still waiting or with a problem stand out.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ResultRows))]
    public partial bool ShowOnlyUnconfirmed { get; set; }

    [ObservableProperty]
    public partial double ProgressValue { get; private set; }

    [ObservableProperty]
    public partial double ProgressMaximum { get; private set; } = 1;

    [ObservableProperty]
    public partial string RunStatus { get; private set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRunError), nameof(RunErrorText))]
    public partial string? RunError { get; private set; }

    public bool HasRunError => RunError is not null;

    public string RunErrorText => RunError ?? string.Empty;

    public bool HasRun => Results is not null;

    public bool CanEdit => !IsRunning && Results is null;

    public bool IsNotRunning => !IsRunning;

    private bool CanRun() => HasChanges && IsConfirmed && !IsRunning && Results is null;

    [RelayCommand(CanExecute = nameof(CanRun), IncludeCancelCommand = true)]
    private async Task RunAsync(CancellationToken cancellationToken)
    {
        if (Plan is not { } plan || _session.Gateway is not { } gateway)
        {
            return;
        }

        IsRunning = true;
        RunError = null;
        ProgressValue = 0;
        ProgressMaximum = Math.Max(1, plan.ChangeCount);
        StartedAt = Clock();
        _runTenantKey = CurrentTenantKey();
        WatchSession();
        _history.Add(this);
        RunStatus = _session.IsDemo ? "Running against the demo tenant…" : "Checking permissions…";
        try
        {
            await _session.EnsureScopesAsync(ActionPlan.RequiredScopes(plan.Kind), cancellationToken);
            RunStatus = "Working…";
            AppLog.ActionStarted(_logger, Title, plan.ChangeCount);
            _session.MarkDataChanged();
            var progress = new Progress<BulkProgress>(p =>
            {
                ProgressValue = p.Completed;
                RunStatus = $"{p.Completed:N0} of {p.Total:N0} done{(p.Failed > 0 ? $" · {p.Failed:N0} failed" : string.Empty)}";
                FailedRequests = p.Failed;
                NotifyTaskProgress();
            });
            var results = await new BulkExecutor(gateway, _logger).ExecuteAsync(plan, progress, cancellationToken, _settings.Current.Concurrency);
            var proposed = plan.Items.GroupBy(i => i.Device.Id, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First().ProposedValue, StringComparer.Ordinal);
            Results = results.Select(r => new ResultRow(r, proposed.GetValueOrDefault(r.Device.Id, string.Empty))).ToList();
            FailedRequests = results.Count(r => r.Outcome == ItemOutcome.Failed);
            RunStatus = Summarise(results);
        }
        catch (AuthenticationFailedException ex)
        {
            RunError = $"{ex.Message} Nothing was changed.";
            RunStatus = string.Empty;
        }
        catch (OperationCanceledException)
        {
            RunError = "Cancelled before any change was made.";
            RunStatus = string.Empty;
        }
        finally
        {
            IsRunning = false;
            FinishedAt = Clock();
            NotifyTaskProgress();
        }

        // Start watching the devices straight away: once now, then every minute (see RunAutoCheckAsync).
        if (CheckAutomaticallyAfterRun && CanCheckStatus)
        {
            AutoCheck = true;
        }
    }

    [RelayCommand(CanExecute = nameof(HasRun))]
    private async Task ExportResultsAsync()
    {
        if (Results is null)
        {
            return;
        }

        var csv = CsvWriter.Write(Results, [
            ("Device name", r => r.DeviceName),
            ("Serial number", r => r.Result.Device.SerialNumber),
            ("Outcome", r => r.OutcomeText),
            ("Message", r => r.Message),
            ("Requested at (UTC)", r => r.Result.RequestedAt?.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture)),
            ("Status now", r => r.StatusNowText),
            ("Status details", r => r.StatusNowDetail),
            ("Last check-in (UTC)", r => r.Verification?.LastCheckIn?.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture)),
            ("Status checked at (UTC)", r => r.Verification is null ? null : LastCheckedAt?.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture)),
            ("Intune device ID", r => r.Result.Device.Id),
        ]);
        if (await ExportWriter.SaveAsync(_dialogs, $"GraphPilot-{Kind}-results-{DateTime.Now:yyyyMMdd-HHmm}.csv", "CSV (comma-separated values)", ".csv", csv) is not null)
        {
            AppLog.FileSaved(_logger, "action results");
        }
    }

    // ---- Task (this action as an entry on the Tasks page) ----

    /// <summary>The tenant this action was prepared for (shown on the Tasks page).</summary>
    public string TenantLabel { get; private set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StartedText), nameof(HasStarted))]
    public partial DateTimeOffset? StartedAt { get; private set; }

    [ObservableProperty]
    public partial DateTimeOffset? FinishedAt { get; private set; }

    public bool HasStarted => StartedAt is not null;

    /// <summary>Requests Intune refused (counted during and after the run).</summary>
    [ObservableProperty]
    public partial int FailedRequests { get; private set; }

    /// <summary>Applying changes or checking status (now, or automatically every minute).</summary>
    public bool IsActive => IsRunning || IsChecking || AutoCheck;

    /// <summary>True while connected to the same tenant the task ran in, so its devices can be checked.</summary>
    public bool IsSameTenant => _runTenantKey is not null && _session.Gateway is not null && _runTenantKey == CurrentTenantKey();

    public string KindGlyph => Kind switch
    {
        BulkActionKind.Sync => "",
        BulkActionKind.Rename => "",
        _ => "",
    };

    public string TaskTitle => $"{Title} · {TotalRequests:N0} device(s)";

    public string StartedText
    {
        get
        {
            if (StartedAt is not { } started)
            {
                return string.Empty;
            }

            var local = started.ToLocalTime();
            var time = local.ToString("t", System.Globalization.CultureInfo.CurrentCulture);
            return local.Date == DateTime.Today ? $"Started today at {time}" : $"Started {local.ToString("d MMM", System.Globalization.CultureInfo.CurrentCulture)} at {time}";
        }
    }

    public string TaskDetailText => $"{StartedText} · {TenantLabel}";

    /// <summary>Segment sizes for the task progress bar: confirmed on devices, waiting, failed, and not yet confirmed.</summary>
    public double ProgressConfirmed => Segments().Confirmed;

    public double ProgressWaiting => Segments().Waiting;

    public double ProgressFailed => Segments().Failed;

    public double ProgressPending => Segments().Pending;

    /// <summary>Colour of the first segment: accent while sending requests, green once confirmed on devices.</summary>
    public StatusSeverity ProgressDoneSeverity => IsRunning ? StatusSeverity.Informational : StatusSeverity.Success;

    public string ProgressLegend
    {
        get
        {
            var total = TotalRequests;
            if (IsRunning)
            {
                return $"Sending requests: {ProgressValue:N0} of {total:N0}{(FailedRequests > 0 ? $" · {FailedRequests:N0} failed" : string.Empty)}";
            }

            if (Results is null)
            {
                return RunError ?? "Not run yet.";
            }

            var (confirmed, waiting, problems, notChecked) = Count();
            var accepted = confirmed + waiting + problems + notChecked;
            var failed = FailedRequests > 0 ? $" · {FailedRequests:N0} refused by Intune" : string.Empty;
            if (LastCheckedAt is null)
            {
                return $"{accepted:N0} of {total:N0} accepted by Intune · not checked on the devices yet{failed}";
            }

            var word = Kind switch { BulkActionKind.Sync => "checked in", BulkActionKind.Rename => "renamed", _ => "confirmed" };
            var percent = total == 0 ? 0 : (int)Math.Round(100.0 * confirmed / total);
            return $"{confirmed:N0} of {total:N0} {word} ({percent}%) · {waiting:N0} waiting" +
                $"{(problems > 0 ? $" · {problems:N0} with a problem" : string.Empty)}{failed}";
        }
    }

    public string TaskStateText => TaskState().Text;

    public StatusSeverity TaskStateSeverity => TaskState().Severity;

    private int TotalRequests => Plan?.ChangeCount ?? 0;

    [RelayCommand]
    private void OpenTask() => _navigation.ShowTask(this);

    [RelayCommand(CanExecute = nameof(IsNotRunning))]
    private void RemoveTask() => _history.Remove(this);

    /// <summary>Called when the task leaves the Tasks page: stops checks and session tracking.</summary>
    public void Detach()
    {
        StopChecking();
        if (_watchingSession)
        {
            _session.PropertyChanged -= OnSessionChanged;
            _watchingSession = false;
        }
    }

    partial void OnIsCheckingChanged(bool value)
    {
        OnPropertyChanged(nameof(IsActive));
        NotifyTaskProgress();
    }

    private string? CurrentTenantKey() =>
        _session.IsDemo ? "demo" : _session.IsLive ? $"live:{_session.Settings?.TenantId}".ToUpperInvariant() : null;

    private void WatchSession()
    {
        if (!_watchingSession)
        {
            _session.PropertyChanged += OnSessionChanged;
            _watchingSession = true;
        }
    }

    private void OnSessionChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not (nameof(Session.Gateway) or nameof(Session.State)))
        {
            return;
        }

        OnPropertyChanged(nameof(IsSameTenant));
        OnPropertyChanged(nameof(CanCheckStatus));
        CheckStatusCommand.NotifyCanExecuteChanged();
        if (!IsSameTenant && AutoCheck)
        {
            StopChecking();
            AutoCheckNote = "Stopped checking: GraphPilot is no longer connected to the tenant this task ran in.";
        }
    }

    private (double Confirmed, double Waiting, double Failed, double Pending) Segments()
    {
        var total = TotalRequests;
        if (total == 0)
        {
            return (0, 0, 0, 1);
        }

        if (IsRunning)
        {
            var done = Math.Min(ProgressValue, total);
            return (Math.Max(0, done - FailedRequests), 0, FailedRequests, total - done);
        }

        if (Results is null)
        {
            return (0, 0, 0, total);
        }

        var (confirmed, waiting, problems, _) = Count();
        var failed = FailedRequests + problems;
        return (confirmed, waiting, failed, Math.Max(0, total - confirmed - waiting - failed));
    }

    private (string Text, StatusSeverity Severity) TaskState()
    {
        if (IsRunning)
        {
            return ("Applying changes", StatusSeverity.Informational);
        }

        if (Results is null)
        {
            return (RunError is null ? "Not run" : "Cancelled", StatusSeverity.Warning);
        }

        if (IsChecking || AutoCheck)
        {
            return (AutoCheck ? "Checking automatically" : "Checking status", StatusSeverity.Informational);
        }

        var (confirmed, waiting, problems, notChecked) = Count();
        if (FailedRequests > 0 || problems > 0)
        {
            return ("Finished with problems", StatusSeverity.Error);
        }

        if (confirmed > 0 && waiting == 0 && notChecked == 0)
        {
            return ("Complete", StatusSeverity.Success);
        }

        return LastCheckedAt is null ? ("Sent · not checked", StatusSeverity.Informational) : ("Waiting for devices", StatusSeverity.Warning);
    }

    /// <summary>Refreshes everything the Tasks page and progress bar show.</summary>
    private void NotifyTaskProgress()
    {
        OnPropertyChanged(nameof(ProgressConfirmed));
        OnPropertyChanged(nameof(ProgressWaiting));
        OnPropertyChanged(nameof(ProgressFailed));
        OnPropertyChanged(nameof(ProgressPending));
        OnPropertyChanged(nameof(ProgressDoneSeverity));
        OnPropertyChanged(nameof(ProgressLegend));
        OnPropertyChanged(nameof(TaskStateText));
        OnPropertyChanged(nameof(TaskStateSeverity));
        OnPropertyChanged(nameof(TaskTitle));
        OnPropertyChanged(nameof(TaskDetailText));
    }

    // ---- Status check: has the change reached the devices? ----

    /// <summary>How often automatic checking reads the devices again.</summary>
    public static readonly TimeSpan AutoCheckInterval = TimeSpan.FromMinutes(1);

    /// <summary>
    /// How long automatic checking keeps going. Online devices normally check in within a few minutes of a request;
    /// a device still waiting after this is almost certainly offline and syncs when it is next online.
    /// </summary>
    public static readonly TimeSpan AutoCheckLimit = TimeSpan.FromMinutes(30);

    private const string AutoCheckLimitText = "30 minutes";

    /// <summary>Why GraphPilot checks once a minute rather than more often; shown under the results.</summary>
    public string CheckIntervalExplanation => Kind == BulkActionKind.SetCategory
        ? "GraphPilot checks automatically, once a minute, until every device shows the new category (for up to 30 minutes)."
        : "GraphPilot checks automatically, once a minute, until every device has a final status (for up to 30 minutes). " +
          "It can't make a device sync sooner: Intune passes the request on, and each device acts on it when it is online and " +
          "awake, usually within a few minutes. Intune only shows a check-in after the device has finished it, so checking more " +
          "often than once a minute would only use up Microsoft Graph's request limits, which slow down every action when reached. " +
          "Devices that are offline sync the next time they come online.";

    /// <summary>Checking starts by itself after a run. Tests that step through checks by hand turn this off.</summary>
    internal bool CheckAutomaticallyAfterRun { get; set; } = true;

    private CancellationTokenSource? _autoCheck;

    /// <summary>Clock and delay used by status checks (replaced in tests).</summary>
    internal Func<DateTimeOffset> Clock { get; set; } = () => DateTimeOffset.UtcNow;

    internal Func<TimeSpan, CancellationToken, Task> Delay { get; set; } = Task.Delay;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanCheckStatus))]
    [NotifyCanExecuteChangedFor(nameof(CheckStatusCommand))]
    public partial bool IsChecking { get; private set; }

    [ObservableProperty]
    public partial string CheckSummary { get; private set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCheckError), nameof(CheckErrorText))]
    public partial string? CheckError { get; private set; }

    public bool HasCheckError => CheckError is not null;

    public string CheckErrorText => CheckError ?? string.Empty;

    /// <summary>
    /// True while devices are being checked every minute, until all have a final status or <see cref="AutoCheckLimit"/>
    /// runs out. Starts by itself after a run, and again from Check status while devices are still waiting.
    /// </summary>
    [ObservableProperty]
    public partial bool AutoCheck { get; set; }

    [ObservableProperty]
    public partial string AutoCheckNote { get; private set; } = string.Empty;

    public DateTimeOffset? LastCheckedAt { get; private set; }

    /// <summary>True when at least one request succeeded, so there is something to check.</summary>
    public bool HasVerifiable => Results?.Any(r => r.CanVerify) == true;

    public bool CanCheckStatus => HasVerifiable && !IsChecking && IsSameTenant;

    public string CheckHint => Kind switch
    {
        BulkActionKind.Sync =>
            "Intune accepting a sync request doesn't mean the device has synced yet: each device checks in when it's online and awake. " +
            "Check status reads each device's last check-in time from Intune to see whether it has synced since your request.",
        BulkActionKind.Rename =>
            "Devices take the new name at their next check-in (Windows devices may also need a restart), and Intune shows it after that. " +
            "Check status reads each device's current name and rename status from Intune.",
        _ => "Category changes usually show in Intune within a minute. Check status reads each device's current category from Intune.",
    };

    partial void OnAutoCheckChanged(bool value)
    {
        OnPropertyChanged(nameof(IsActive));
        NotifyTaskProgress();
        if (value)
        {
            _ = RunAutoCheckAsync();
        }
        else
        {
            CancelAutoCheck();
        }
    }

    /// <summary>Stops automatic checking, for example when leaving the page.</summary>
    public void StopChecking()
    {
        CancelAutoCheck();
        AutoCheck = false;
    }

    /// <summary>
    /// Checks now. If devices are still waiting and automatic checking had stopped, it starts again from the next
    /// minute, with a fresh time limit.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanCheckStatus))]
    private async Task CheckStatusAsync()
    {
        var finished = await CheckOnceAsync(CancellationToken.None).ConfigureAwait(true);
        if (!finished && !AutoCheck && IsSameTenant)
        {
            _skipFirstAutoCheck = true;
            AutoCheck = true;
        }
    }

    /// <summary>Set when the caller has just checked, so the automatic loop waits a minute before its first check.</summary>
    private bool _skipFirstAutoCheck;

    /// <summary>
    /// Reads every accepted device from Intune once (read permission only) and updates its status.
    /// Devices with a final status (confirmed, failed, gone) aren't read again.
    /// </summary>
    /// <returns>True when there is nothing left to wait for.</returns>
    internal async Task<bool> CheckOnceAsync(CancellationToken cancellationToken)
    {
        if (Results is null || IsChecking)
        {
            return true;
        }

        if (!IsSameTenant || _session.Gateway is not { } gateway)
        {
            // Device IDs belong to the tenant the task ran in; checking them anywhere else would be meaningless.
            CheckError = $"This task ran against {TenantLabel}. Connect to it again (Connection page) to check status.";
            return true;
        }

        var rows = Results.Where(r => r.CanVerify && r.Verification?.IsFinal != true).ToList();
        if (rows.Count == 0)
        {
            UpdateCheckSummary();
            return true;
        }

        IsChecking = true;
        CheckError = null;
        CheckSummary = $"Checking {rows.Count:N0} device(s) in Intune…";
        var done = 0;
        var authFailed = 0;
        using var gate = new SemaphoreSlim(_settings.Current.Concurrency);
        try
        {
            await Task.WhenAll(rows.Select(row => CheckRowAsync(row))).ConfigureAwait(true);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Stopped (page left or automatic checking turned off); rows already read keep their status.
        }
        finally
        {
            IsChecking = false;
            LastCheckedAt = Clock();
            UpdateCheckSummary();
            if (ShowOnlyUnconfirmed)
            {
                OnPropertyChanged(nameof(ResultRows));
            }

            NotifyTaskProgress();
        }

        var counts = Count();
        AppLog.StatusChecked(_logger, Title, counts.Confirmed, counts.Waiting, counts.Problems);
        return authFailed > 0 || Results.Where(r => r.CanVerify).All(r => r.Verification?.IsFinal == true);

        async Task CheckRowAsync(ResultRow row)
        {
            await gate.WaitAsync(cancellationToken).ConfigureAwait(true);
            try
            {
                if (Volatile.Read(ref authFailed) > 0)
                {
                    return;
                }

                VerifyResult result;
                try
                {
                    var status = await gateway.GetDeviceStatusAsync(row.Result.Device.Id, cancellationToken).ConfigureAwait(true);
                    result = ActionVerifier.Evaluate(Kind, row.ProposedValue, row.Result.RequestedAt!.Value, status, Clock());
                }
                catch (GraphRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
                {
                    result = ActionVerifier.NotFound();
                }
                catch (GraphRequestException ex)
                {
                    result = ActionVerifier.Error($"{ex.Message} {ex.Remedy}".Trim());
                }
                catch (HttpRequestException ex)
                {
                    result = ActionVerifier.Error(ex.Message);
                }
                catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    result = ActionVerifier.Error("the request timed out.");
                }
                catch (AuthenticationFailedException ex)
                {
                    // Every other device would fail the same way, so stop instead of prompting repeatedly.
                    Interlocked.Increment(ref authFailed);
                    CheckError = $"{ex.Message} Sign in again from the Connection page, then check again.";
                    return;
                }

                row.Verification = result;
                NotifyTaskProgress();
                var finished = Interlocked.Increment(ref done);
                CheckSummary = $"Checking device(s) in Intune… {finished:N0} of {rows.Count:N0}";
            }
            finally
            {
                gate.Release();
            }
        }
    }

    private async Task RunAutoCheckAsync()
    {
        CancelAutoCheck();
        var cts = new CancellationTokenSource();
        _autoCheck = cts;
        var started = Clock();
        var skipCheck = _skipFirstAutoCheck;
        _skipFirstAutoCheck = false;
        AutoCheckNote = $"Checking automatically every minute until every device has a final status (for up to {AutoCheckLimitText}).";
        try
        {
            while (!cts.IsCancellationRequested)
            {
                if (!skipCheck && await CheckOnceAsync(cts.Token).ConfigureAwait(true))
                {
                    AutoCheckNote = HasCheckError ? "Stopped checking: sign-in is needed." : "Stopped checking: every device has a final status.";
                    break;
                }

                skipCheck = false;

                if (Clock() - started >= AutoCheckLimit)
                {
                    AutoCheckNote = $"Stopped checking after {AutoCheckLimitText}. Devices that are still waiting are probably offline; select Check status to look again later.";
                    break;
                }

                AutoCheckNote = $"Checking automatically. Next check at {(Clock() + AutoCheckInterval).ToLocalTime():t}; stops after {AutoCheckLimitText}.";
                await Delay(AutoCheckInterval, cts.Token).ConfigureAwait(true);
            }
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            AutoCheckNote = string.Empty;
        }
#pragma warning disable CA1031 // Fire-and-forget loop: report problems in the UI and the log rather than crash the app.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            CheckError = $"Automatic checking stopped: {ex.Message}";
            AppLog.UnhandledError(_logger, ex, "automatic status check");
        }
        finally
        {
            if (ReferenceEquals(_autoCheck, cts))
            {
                _autoCheck = null;
                AutoCheck = false;
            }

            cts.Dispose();
        }
    }

    private void CancelAutoCheck()
    {
        var cts = _autoCheck;
        _autoCheck = null;
        if (cts is not null)
        {
            cts.Cancel();
            AutoCheckNote = string.Empty;
        }
    }

    private (int Confirmed, int Waiting, int Problems, int NotChecked) Count()
    {
        var rows = (Results ?? []).Where(r => r.CanVerify).ToList();
        return (
            rows.Count(r => r.Verification?.State == VerifyState.Confirmed),
            rows.Count(r => r.Verification?.State == VerifyState.Waiting),
            rows.Count(r => r.Verification?.State is VerifyState.Failed or VerifyState.NotFound or VerifyState.Error),
            rows.Count(r => r.Verification is null || r.Verification.State == VerifyState.NotChecked));
    }

    private void UpdateCheckSummary()
    {
        var (confirmed, waiting, problems, notChecked) = Count();
        var total = confirmed + waiting + problems + notChecked;
        if (total == 0 || LastCheckedAt is not { } at)
        {
            CheckSummary = string.Empty;
            return;
        }

        var confirmedWord = Kind switch
        {
            BulkActionKind.Sync => "checked in",
            BulkActionKind.Rename => "renamed",
            _ => "confirmed",
        };
        var time = at.ToLocalTime().ToString("t", System.Globalization.CultureInfo.CurrentCulture);
        if (confirmed == total)
        {
            CheckSummary = $"Checked at {time}: all {total:N0} device(s) {confirmedWord}.";
            return;
        }

        var parts = new List<string> { $"{confirmed:N0} {confirmedWord}", $"{waiting:N0} waiting" };
        if (problems > 0)
        {
            parts.Add($"{problems:N0} with a problem");
        }

        if (notChecked > 0)
        {
            parts.Add($"{notChecked:N0} not checked");
        }

        CheckSummary = $"Checked at {time}: {string.Join(" · ", parts)}.";
    }

    /// <summary>Leaving is always allowed: a running task keeps going and stays on the Tasks page.</summary>
    [RelayCommand]
    private void GoBack() => _navigation.GoBack();

    // ---- Script and manual routes ----

    [RelayCommand(CanExecute = nameof(HasChanges))]
    private void CopyScript() => _clipboard.SetText(ScriptText);

    [RelayCommand(CanExecute = nameof(HasChanges))]
    private async Task SaveScriptAsync()
    {
        if (await ExportWriter.SaveAsync(_dialogs, $"GraphPilot-{Kind}-{DateTime.Now:yyyyMMdd-HHmm}.ps1", "PowerShell script", ".ps1", ScriptText) is not null)
        {
            AppLog.FileSaved(_logger, "a PowerShell script");
        }
    }

    [RelayCommand]
    private void OpenAdminCenter() => _shell.OpenUri(new Uri(ManualGuide.AdminCenterUrl));

    private void RebuildPlan()
    {
        if (Results is not null || _devices.Count == 0)
        {
            return;
        }

        ConfigError = null;
        ActionPlan? plan = null;
        switch (Kind)
        {
            case BulkActionKind.Sync:
                plan = ActionPlanner.PlanSync(_devices);
                break;
            case BulkActionKind.Rename when UseMapping:
                var mapping = RenameMapping.Parse(MappingText);
                if (mapping.Map.Count == 0)
                {
                    ConfigError = string.IsNullOrWhiteSpace(MappingText) ? "Paste lines in the form SERIAL,New name." : string.Join(" ", mapping.Errors.Take(3));
                    break;
                }

                plan = ActionPlanner.PlanRenameFromMapping(_devices, mapping.Map);
                if (mapping.Errors.Count > 0)
                {
                    ConfigError = $"{mapping.Errors.Count} line(s) ignored: {string.Join(" ", mapping.Errors.Take(2))}";
                }
                else if (plan.Items.Count < mapping.Map.Count)
                {
                    ConfigError = $"{mapping.Map.Count - plan.Items.Count} serial(s) in the list don't match any selected device.";
                }

                break;
            case BulkActionKind.Rename:
                if (NameTemplate.TryParse(TemplateText, out var template, out var error))
                {
                    plan = ActionPlanner.PlanRenameFromTemplate(_devices, template!);
                }
                else
                {
                    ConfigError = error;
                }

                break;
            case BulkActionKind.SetCategory when SelectedCategory is not null:
                plan = ActionPlanner.PlanSetCategory(_devices, SelectedCategory);
                break;
        }

        Plan = plan;
        PlanRows = plan?.Items.Select(i => new PlanRow(i)).ToList() ?? [];
        ScriptText = plan is { ChangeCount: > 0 }
            ? PowerShellScriptBuilder.Build(plan, _session.Settings?.TenantId, AppInfo.Version, DateTimeOffset.Now)
            : "# Nothing to do yet: configure the action so at least one device will change.";
        Guidance = plan is { ChangeCount: > 0 } ? ManualGuide.For(plan) : null;
        IsConfirmed = false;
    }

    private static string SuggestTemplate(IReadOnlyList<ManagedDeviceInfo> devices) =>
        devices.All(d => d.Platform == DevicePlatform.Windows) ? "PC-{serial:-8}" : "Device-{serial:-6}";

    private static string Summarise(IReadOnlyList<ItemResult> results)
    {
        var ok = results.Count(r => r.Outcome == ItemOutcome.Succeeded);
        var failed = results.Count(r => r.Outcome == ItemOutcome.Failed);
        var cancelled = results.Count(r => r.Outcome == ItemOutcome.Cancelled);
        var text = $"Finished: {ok:N0} succeeded, {failed:N0} failed";
        return cancelled > 0 ? $"{text}, {cancelled:N0} not run (cancelled)." : $"{text}.";
    }
}
