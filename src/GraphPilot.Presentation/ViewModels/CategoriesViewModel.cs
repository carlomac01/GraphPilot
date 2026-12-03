// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GraphPilot.Core.Actions;
using GraphPilot.Core.Auth;
using GraphPilot.Core.Graph;
using GraphPilot.Core.Models;
using GraphPilot.Presentation.Services;
using Microsoft.Extensions.Logging;

namespace GraphPilot.Presentation.ViewModels;

/// <summary>The create and edit dialogs shared by the Categories page and the Set category action.</summary>
public static class CategoryPrompts
{
    public static TextPrompt Create(IReadOnlyList<DeviceCategory> existing) => new(
        "New device category",
        "Devices can then be put in this category with Set category, or by users when they enrol.",
        "Create",
        Fields(string.Empty, string.Empty),
        values => DeviceCategoryRules.Validate(values[0], values[1], existing));

    public static TextPrompt Edit(DeviceCategory category, IReadOnlyList<DeviceCategory> existing)
    {
        ArgumentNullException.ThrowIfNull(category);
        return new TextPrompt(
            "Rename device category",
            "Devices in this category keep it and show the new name.",
            "Save",
            Fields(category.DisplayName, category.Description ?? string.Empty),
            values => DeviceCategoryRules.Validate(values[0], values[1], existing, category.Id));
    }

    private static PromptField[] Fields(string name, string description) =>
    [
        new("Name", name, "For example: Sales laptops 2026", DeviceCategoryRules.MaxNameLength, Required: true),
        new("Description (optional)", description, "Shown to admins in Intune", DeviceCategoryRules.MaxDescriptionLength),
    ];
}

/// <summary>One category in the list.</summary>
public sealed class CategoryRowViewModel(DeviceCategory category, int? deviceCount)
{
    public DeviceCategory Category { get; } = category;

    public string Name => Category.DisplayName;

    public string DescriptionText => Category.Description ?? string.Empty;

    public int? DeviceCount { get; } = deviceCount;

    public string DeviceCountText => DeviceCount switch
    {
        null => "…",
        1 => "1 device",
        var n => $"{n:N0} devices",
    };

    public override string ToString() => $"{Name}, {DeviceCountText}";
}

/// <summary>State and commands for the Categories page: list, create, rename and delete Intune device categories.</summary>
public sealed partial class CategoriesViewModel : ObservableObject
{
    private readonly DevicesViewModel _devices;
    private readonly IDialogService _dialogs;
    private readonly IClipboardService _clipboard;
    private readonly IShellService _shell;
    private readonly ILogger _logger;
    private IReadOnlyList<DeviceCategory> _categories = [];
    private IIntuneGateway? _loadedGateway;
    private int _loadedVersion = -1;
    private Task? _loadTask;

    public CategoriesViewModel(
        Session session,
        DevicesViewModel devices,
        IDialogService dialogs,
        IClipboardService clipboard,
        IShellService shell,
        ILogger<CategoriesViewModel> logger)
    {
        Session = session;
        _devices = devices;
        _dialogs = dialogs;
        _clipboard = clipboard;
        _shell = shell;
        _logger = logger;
        Session.PropertyChanged += OnSessionChanged;
        _devices.PropertyChanged += OnDevicesChanged;
    }

    public Session Session { get; }

    public static string AdminCenterPath => DeviceCategoryRules.AdminCenterPath;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty), nameof(SummaryText))]
    public partial IReadOnlyList<CategoryRowViewModel> Rows { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection), nameof(SelectedName), nameof(PowerShellText))]
    [NotifyCanExecuteChangedFor(nameof(RenameCommand), nameof(DeleteCommand))]
    public partial int SelectedIndex { get; set; } = -1;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty), nameof(IsIdle))]
    [NotifyCanExecuteChangedFor(nameof(RefreshCommand), nameof(CreateCommand), nameof(RenameCommand), nameof(DeleteCommand))]
    public partial bool IsBusy { get; private set; }

    [ObservableProperty]
    public partial string BusyText { get; private set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus), nameof(StatusSeverity), nameof(StatusTitle), nameof(StatusText))]
    public partial StatusMessage? Status { get; private set; }

    public bool HasStatus => Status is not null;

    public StatusSeverity StatusSeverity => Status?.Severity ?? StatusSeverity.Informational;

    public string StatusTitle => Status?.Title ?? string.Empty;

    public string StatusText => Status?.Message ?? string.Empty;

    public bool IsIdle => !IsBusy;

    public bool CanChange => IsIdle && Session.IsConnected;

    public bool HasSelection => Selected is not null;

    public string SelectedName => Selected?.Name ?? string.Empty;

    public bool IsEmpty => !IsBusy && Rows.Count == 0;

    public string EmptyTitle => Session.IsConnected ? "No device categories" : "Not connected";

    public string EmptyText => Session.IsConnected
        ? "This tenant has no device categories yet. Choose New category to create one."
        : "Connect to your tenant, or open the demo tenant, to manage device categories.";

    public string SummaryText
    {
        get
        {
            if (!Session.IsConnected)
            {
                return "Not connected";
            }

            var categories = Rows.Count == 1 ? "1 category" : $"{Rows.Count:N0} categories";
            if (!_devices.HasDeviceData || _devices.IsLoading)
            {
                return $"{categories} · counting devices…";
            }

            var (_, unassigned) = DeviceCategoryRules.CountDevices(_devices.LoadedDevices, _categories);
            return $"{categories} · {unassigned:N0} device(s) without a category";
        }
    }

    public string PowerShellText => DeviceCategoryRules.PowerShell(Selected?.Category);

    private CategoryRowViewModel? Selected => SelectedIndex >= 0 && SelectedIndex < Rows.Count ? Rows[SelectedIndex] : null;

    /// <summary>Called when the page is shown: loads on first visit and after tenant data changed.</summary>
    public Task EnsureCurrentAsync() =>
        Session.Gateway is not null && (!ReferenceEquals(_loadedGateway, Session.Gateway) || _loadedVersion != Session.DataVersion)
            ? RefreshAsync()
            : Task.CompletedTask;

    /// <summary>Reloads the categories (overlapping calls share one load), then device counts.</summary>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    public Task RefreshAsync()
    {
        if (_loadTask is { IsCompleted: false })
        {
            return _loadTask;
        }

        _loadTask = RunAsync("Loading device categories…", LoadCoreAsync, changesData: false);
        return _loadTask;
    }

    [RelayCommand(CanExecute = nameof(CanChange))]
    private async Task CreateAsync()
    {
        var values = await _dialogs.PromptAsync(CategoryPrompts.Create(_categories)).ConfigureAwait(true);
        if (values is null)
        {
            return;
        }

        string? createdId = null;
        await RunAsync("Creating category…", async gateway =>
        {
            await Session.EnsureScopesAsync(GraphScopes.ReadWrite, CancellationToken.None).ConfigureAwait(true);
            var created = await gateway.CreateDeviceCategoryAsync(values[0].Trim(), Optional(values[1]), CancellationToken.None).ConfigureAwait(true);
            createdId = created.Id;
            AppLog.CategoryCreated(_logger, created.DisplayName, created.Id);
            Status = new StatusMessage(StatusSeverity.Success, $"Created \"{created.DisplayName}\"",
                "Put devices in it with Set category on the Devices page.");
        }).ConfigureAwait(true);
        Select(createdId);
    }

    [RelayCommand(CanExecute = nameof(CanEditSelection))]
    private async Task RenameAsync()
    {
        if (Selected is not { } row)
        {
            return;
        }

        var old = row.Category;
        var values = await _dialogs.PromptAsync(CategoryPrompts.Edit(old, _categories)).ConfigureAwait(true);
        if (values is null)
        {
            return;
        }

        var name = values[0].Trim();
        var description = Optional(values[1]);
        var renamed = !string.Equals(name, old.DisplayName, StringComparison.Ordinal);
        if (!renamed && string.Equals(description ?? string.Empty, old.Description ?? string.Empty, StringComparison.Ordinal))
        {
            return;
        }

        if (renamed && !await _dialogs.ConfirmAsync(
                $"Rename \"{old.DisplayName}\" to \"{name}\"?",
                $"{Impact(row, "will show the new name straight away.")}\n\n" +
                $"Check Microsoft Entra dynamic groups first: a rule such as device.deviceCategory -eq \"{old.DisplayName}\" stops matching " +
                "after the rename, so those devices leave the group and can lose the apps and policies assigned to it. " +
                "Update those rules to the new name.",
                "Rename").ConfigureAwait(true))
        {
            return;
        }

        await RunAsync("Saving category…", async gateway =>
        {
            await Session.EnsureScopesAsync(GraphScopes.ReadWrite, CancellationToken.None).ConfigureAwait(true);
            await gateway.UpdateDeviceCategoryAsync(old.Id, name, description, CancellationToken.None).ConfigureAwait(true);
            AppLog.CategoryRenamed(_logger, old.Id, old.DisplayName, name);
            Status = renamed
                ? new StatusMessage(StatusSeverity.Success, $"Renamed to \"{name}\"", $"Remember to update any dynamic group rules that use \"{old.DisplayName}\".")
                : new StatusMessage(StatusSeverity.Success, $"Saved \"{name}\"", "The description was updated.");
        }).ConfigureAwait(true);
        Select(old.Id);
    }

    [RelayCommand(CanExecute = nameof(CanEditSelection))]
    private async Task DeleteAsync()
    {
        if (Selected is not { } row)
        {
            return;
        }

        var category = row.Category;
        if (!await _dialogs.ConfirmAsync(
                $"Delete \"{category.DisplayName}\"?",
                $"{Impact(row, "will show as unassigned in Intune, and dynamic groups that use this category will lose them.")} " +
                "Deleting can't be undone: you'd have to create the category again and reassign the devices.\n\n" +
                "Tip: on the Devices page, filter by this category and export the list first.",
                "Delete").ConfigureAwait(true))
        {
            return;
        }

        await RunAsync("Deleting category…", async gateway =>
        {
            await Session.EnsureScopesAsync(GraphScopes.ReadWrite, CancellationToken.None).ConfigureAwait(true);
            await gateway.DeleteDeviceCategoryAsync(category.Id, CancellationToken.None).ConfigureAwait(true);
            AppLog.CategoryDeleted(_logger, category.DisplayName, category.Id);
            Status = new StatusMessage(StatusSeverity.Success, $"Deleted \"{category.DisplayName}\"", "Its devices are now unassigned.");
        }).ConfigureAwait(true);
    }

    [RelayCommand]
    private void CopyPowerShell()
    {
        _clipboard.SetText(PowerShellText);
        Status = new StatusMessage(StatusSeverity.Success, "PowerShell copied", "Paste it into a PowerShell window that has the Microsoft Graph modules installed.");
    }

    [RelayCommand]
    private void OpenAdminCenter() => _shell.OpenUri(new Uri(ManualGuide.AdminCenterUrl));

    [RelayCommand]
    private void DismissStatus() => Status = null;

    private bool CanEditSelection() => CanChange && HasSelection;

    /// <summary>"N devices in this category {consequence}", using the loaded device count when known.</summary>
    private static string Impact(CategoryRowViewModel row, string consequence) => row.DeviceCount switch
    {
        null => $"Devices in this category {consequence}",
        0 => "No devices are in this category right now.",
        1 => $"1 device in this category {consequence}",
        var n => $"{n:N0} devices in this category {consequence}",
    };

    private async Task LoadCoreAsync(IIntuneGateway gateway)
    {
        var version = Session.DataVersion;
        var categories = await gateway.ListDeviceCategoriesAsync(CancellationToken.None).ConfigureAwait(true);
        if (!ReferenceEquals(gateway, Session.Gateway))
        {
            return; // The connection changed while loading.
        }

        _categories = categories;
        _loadedGateway = gateway;
        _loadedVersion = version;
        BuildRows();

        // Device counts come from the Devices page's data; load it if needed (it reloads after changes too).
        await _devices.EnsureCurrentAsync().ConfigureAwait(true);
        BuildRows();
    }

    /// <summary>Runs one operation with busy state and turns failures into a status message.</summary>
    private async Task RunAsync(string busyText, Func<IIntuneGateway, Task> work, bool changesData = true)
    {
        if (Session.Gateway is not { } gateway)
        {
            BuildRows();
            return;
        }

        IsBusy = true;
        BusyText = busyText;
        var succeeded = false;
        try
        {
            await work(gateway).ConfigureAwait(true);
            succeeded = true;
        }
        catch (GraphRequestException ex)
        {
            Fail(ex.Message, ex.Remedy);
        }
        catch (AuthenticationFailedException ex)
        {
            Fail(ex.Message, "Sign in again from the Connection page if this continues.");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            Fail(ex is TaskCanceledException ? "The request timed out." : ex.Message, "Check your connection and try again.");
        }
        finally
        {
            IsBusy = false;
            BusyText = string.Empty;
        }

        if (succeeded && changesData)
        {
            // Devices show category names, so they reload too; then this list reloads with fresh counts.
            Session.MarkDataChanged();
            await RunAsync("Loading device categories…", LoadCoreAsync, changesData: false).ConfigureAwait(true);
        }
    }

    private void Fail(string message, string? remedy)
    {
        Status = new StatusMessage(StatusSeverity.Error, "That didn't work", string.IsNullOrWhiteSpace(remedy) ? message : $"{message} {remedy}");
        AppLog.CategoryChangeFailed(_logger, message);
    }

    private void BuildRows()
    {
        var selectedId = Selected?.Category.Id;
        IReadOnlyDictionary<string, int>? counts = null;
        if (_devices.HasDeviceData && !_devices.IsLoading)
        {
            counts = DeviceCategoryRules.CountDevices(_devices.LoadedDevices, _categories).ByCategoryId;
        }

        Rows = Session.IsConnected
            ? _categories.Select(c => new CategoryRowViewModel(c, counts?.GetValueOrDefault(c.Id))).ToList()
            : [];
        Select(selectedId);
        NotifyStateTexts();
    }

    private void Select(string? categoryId)
    {
        var index = categoryId is null ? -1 : Rows.ToList().FindIndex(r => string.Equals(r.Category.Id, categoryId, StringComparison.OrdinalIgnoreCase));
        if (SelectedIndex == index)
        {
            OnPropertyChanged(nameof(SelectedIndex));
            OnPropertyChanged(nameof(PowerShellText));
        }

        SelectedIndex = index;
    }

    private void NotifyStateTexts()
    {
        OnPropertyChanged(nameof(EmptyTitle));
        OnPropertyChanged(nameof(EmptyText));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(SummaryText));
        OnPropertyChanged(nameof(CanChange));
        CreateCommand.NotifyCanExecuteChanged();
        RenameCommand.NotifyCanExecuteChanged();
        DeleteCommand.NotifyCanExecuteChanged();
    }

    private static string? Optional(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private void OnSessionChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(Session.Gateway) or nameof(Session.State))
        {
            _categories = [];
            _loadedGateway = null;
            _loadedVersion = -1;
            Status = null;
            BuildRows();
        }
    }

    private void OnDevicesChanged(object? sender, PropertyChangedEventArgs e)
    {
        // Device counts appear (or update) when the Devices data finishes loading.
        if (e.PropertyName == nameof(DevicesViewModel.IsLoading) && !_devices.IsLoading && _categories.Count > 0)
        {
            BuildRows();
        }
    }
}
