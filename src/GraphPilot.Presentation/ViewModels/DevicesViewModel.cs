// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GraphPilot.Core.Actions;
using GraphPilot.Core.Auth;
using GraphPilot.Core.Export;
using GraphPilot.Core.Graph;
using GraphPilot.Core.Models;
using GraphPilot.Core.Querying;
using GraphPilot.Presentation.Services;
using Microsoft.Extensions.Logging;

namespace GraphPilot.Presentation.ViewModels;

/// <summary>One device in the list. Keeps its checked state across filtering and reloads.</summary>
public sealed partial class DeviceRowViewModel(ManagedDeviceInfo device) : ObservableObject
{
    public ManagedDeviceInfo Device { get; private set; } = device;

    [ObservableProperty]
    public partial bool IsChecked { get; set; }

    public string Name => Device.DeviceName;

    public string Serial => Device.SerialNumber ?? string.Empty;

    /// <summary>Operating system name, for example "iPadOS"; "Unknown" when Intune reports none.</summary>
    public string PlatformText => DeviceKinds.PlatformName(Device) is { Length: > 0 } name ? name : "Unknown";

    /// <summary>Operating system with major version, for example "Windows 11", shown as a tag in the list.</summary>
    public string OsLabel => DeviceKinds.OsLabel(Device) is { Length: > 0 } label ? label : "Unknown";

    /// <summary>For example "Windows 11 (10.0.26100.3194)": the tag's tooltip and the details pane.</summary>
    public string OsDetail => string.IsNullOrWhiteSpace(Device.OsVersion) ? OsLabel : $"{OsLabel} ({Device.OsVersion.Trim()})";

    public string KindText => DeviceKinds.DisplayName(Device.Kind);

    /// <summary>Screen-reader name of the row, for example "LT-2501, Laptop, Windows 11".</summary>
    public string AccessibleName => $"{Name}, {KindText}, {OsLabel}";

    /// <summary>Segoe Fluent Icons glyph for the kind of device (laptop, phone and so on).</summary>
    public string KindGlyph => DeviceGlyphs.For(Device.Kind);

    public string Model => Device.Model ?? string.Empty;

    public string User => Device.UserDisplayName ?? string.Empty;

    public string Upn => Device.UserPrincipalName ?? string.Empty;

    public string Category => Device.DeviceCategoryDisplayName ?? string.Empty;

    public string Compliance => Device.ComplianceState ?? string.Empty;

    public string Ownership => Device.ManagedDeviceOwnerType ?? string.Empty;

    public string OsVersion => Device.OsVersion ?? string.Empty;

    public string Supervised => Device.IsSupervised switch { true => "Yes", false => "No", _ => "Not applicable" };

    public string Id => Device.Id;

    public string EntraId => Device.AzureAdDeviceId ?? string.Empty;

    public string HardwareText => string.Join(" · ", new[] { Device.Manufacturer, Device.Model }.Where(s => !string.IsNullOrWhiteSpace(s)));

    public string LastSyncText => Device.LastSyncDateTime is { } d && d.Year > 2000 ? d.ToLocalTime().ToString("g", CultureInfo.CurrentCulture) : "Never";

    public string EnrolledText => Device.EnrolledDateTime?.ToLocalTime().ToString("d", CultureInfo.CurrentCulture) ?? string.Empty;

    public void Update(ManagedDeviceInfo device)
    {
        Device = device;
        OnPropertyChanged(string.Empty);
    }

    public override string ToString() => Device.DeviceName;
}

public sealed partial class FacetOptionViewModel(FacetGroupViewModel group, string value, int count) : ObservableObject
{
    public string Value { get; } = value;

    public int Count { get; } = count;

    public string CountText => Count.ToString("N0", CultureInfo.CurrentCulture);

    public string Label => $"{Value} ({Count})";

    /// <summary>Device-type options show their device symbol; other options have none.</summary>
    public string Glyph { get; } = group.Kind == FacetKind.DeviceType ? DeviceGlyphs.For(DeviceKinds.FromDisplayName(value)) : string.Empty;

    public bool HasGlyph => Glyph.Length > 0;

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    partial void OnIsSelectedChanged(bool value) => group.OnOptionChanged();

    public override string ToString() => Label;
}

public sealed class FacetGroupViewModel
{
    private readonly Action _changed;

    public FacetGroupViewModel(Facet facet, IReadOnlySet<string> previouslySelected, Action changed)
    {
        _changed = changed;
        Kind = facet.Kind;
        Title = facet.Title;
        Options = [.. facet.Values.Select(v => new FacetOptionViewModel(this, v.Value, v.Count) { IsSelected = previouslySelected.Contains(v.Value) })];
    }

    public FacetKind Kind { get; }

    public string Title { get; }

    /// <summary>Segoe Fluent Icons glyph shown beside the group's heading.</summary>
    public string Glyph => DeviceGlyphs.For(Kind);

    public IReadOnlyList<FacetOptionViewModel> Options { get; }

    public bool IsExpanded { get; set; } = true;

    public HashSet<string> Selected => Options.Where(o => o.IsSelected).Select(o => o.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);

    internal void OnOptionChanged() => _changed();

    public override string ToString() => Title;
}

/// <summary>State and commands for the Devices page.</summary>
public sealed partial class DevicesViewModel : ObservableObject
{
    private readonly ILogger<DevicesViewModel> _logger;
    private readonly IDialogService _dialogs;
    private readonly INavigationService _navigation;
    private readonly Dictionary<string, DeviceRowViewModel> _rows = new(StringComparer.Ordinal);
    private bool _suspendFilter;
    private int _loadedVersion = -1;
    private Task? _loadTask;

    public DevicesViewModel(Session session, IDialogService dialogs, INavigationService navigation, ILogger<DevicesViewModel> logger)
    {
        Session = session;
        _dialogs = dialogs;
        _navigation = navigation;
        _logger = logger;
        Session.PropertyChanged += OnSessionChanged;
    }

    public Session Session { get; }

    public ObservableCollection<FacetGroupViewModel> Facets { get; } = [];

    /// <summary>Every field the list can be sorted by, in <see cref="DeviceSorter.Fields"/> order (the sort menu).</summary>
    public static IReadOnlyList<string> SortFieldNames { get; } = [.. DeviceSorter.Fields.Select(DeviceSorter.DisplayName)];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CountText), nameof(IsEmpty))]
    public partial IReadOnlyList<DeviceRowViewModel> Rows { get; private set; } = [];

    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    /// <summary>Index into <see cref="SortFieldNames"/>; bound to the sort menu.</summary>
    [ObservableProperty]
    public partial int SortFieldIndex { get; set; }

    [ObservableProperty]
    public partial bool SortDescending { get; private set; }

    public DeviceSortField SortField =>
        SortFieldIndex >= 0 && SortFieldIndex < DeviceSorter.Fields.Count ? DeviceSorter.Fields[SortFieldIndex] : DeviceSortField.Name;

    /// <summary>For example "Sorted by Last check-in, newest first".</summary>
    public string SortSummary => $"Sorted by {DeviceSorter.DisplayName(SortField)}, {DeviceSorter.DirectionText(SortField, SortDescending)}";

    public string SortDirectionText => DeviceSorter.DirectionText(SortField, SortDescending);

    /// <summary>Segoe Fluent Icons: sort ascending or descending.</summary>
    public string SortDirectionGlyph => SortDescending ? "" : "";

    public string NameSortGlyph => HeaderGlyph(DeviceSortField.Name);

    public string PlatformSortGlyph => HeaderGlyph(DeviceSortField.Platform);

    public string SerialSortGlyph => HeaderGlyph(DeviceSortField.Serial);

    public string ModelSortGlyph => HeaderGlyph(DeviceSortField.Model);

    public string UserSortGlyph => HeaderGlyph(DeviceSortField.User);

    public string CategorySortGlyph => HeaderGlyph(DeviceSortField.Category);

    public string LastCheckInSortGlyph => HeaderGlyph(DeviceSortField.LastCheckIn);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty), nameof(IsIdle))]
    [NotifyCanExecuteChangedFor(nameof(RefreshCommand))]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    public partial string LoadingText { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty), nameof(HasError), nameof(ErrorText))]
    public partial string? ErrorMessage { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection), nameof(SelectionText))]
    [NotifyCanExecuteChangedFor(nameof(SyncCommand), nameof(RenameCommand), nameof(SetCategoryCommand), nameof(ClearSelectionCommand))]
    public partial int CheckedCount { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCurrent))]
    public partial DeviceRowViewModel? CurrentRow { get; set; }

    public bool HasCurrent => CurrentRow is not null;

    public bool HasError => ErrorMessage is not null;

    public string ErrorText => ErrorMessage ?? string.Empty;

    public bool IsIdle => !IsLoading;

    public bool HasLoaded => _rows.Count > 0;

    /// <summary>True once the current tenant's devices have loaded at least once (counts on other pages can use them).</summary>
    public bool HasDeviceData => _loadedVersion >= 0;

    /// <summary>Snapshot of every loaded device, regardless of search and filters.</summary>
    public IReadOnlyList<ManagedDeviceInfo> LoadedDevices => _rows.Values.Select(r => r.Device).ToList();

    public bool IsEmpty => !IsLoading && ErrorMessage is null && Rows.Count == 0;

    public string EmptyTitle => !Session.IsConnected ? "Not connected"
        : _rows.Count == 0 ? "No devices"
        : "No matching devices";

    public string EmptyText => !Session.IsConnected ? "Connect to your tenant, or open the demo tenant, to see devices."
        : _rows.Count == 0 ? "No managed devices were returned for this tenant."
        : "No devices match the current search and filters.";

    public string CountText => Session.IsConnected
        ? $"Showing {Rows.Count:N0} of {_rows.Count:N0} devices"
        : "Not connected";

    public bool HasSelection => CheckedCount > 0;

    public string SelectionText => CheckedCount == 0 ? "No devices selected" : $"{CheckedCount:N0} selected";

    partial void OnSearchTextChanged(string value) => ApplyFilter();

    /// <summary>A field picked from the sort menu starts in its natural direction (newest first for dates).</summary>
    partial void OnSortFieldIndexChanged(int value)
    {
        SortDescending = DeviceSorter.DefaultDescending(SortField);
        OnSortChanged();
    }

    /// <summary>Column header click: sorts by that column, or reverses the direction if it is already the sort column.</summary>
    [RelayCommand]
    private void SortByColumn(string? fieldName)
    {
        if (!Enum.TryParse<DeviceSortField>(fieldName, ignoreCase: false, out var field) || !Enum.IsDefined(field))
        {
            return;
        }

        if (field == SortField)
        {
            ToggleSortDirection();
        }
        else
        {
            SortFieldIndex = DeviceSorter.Fields.ToList().IndexOf(field);
        }
    }

    [RelayCommand]
    private void ToggleSortDirection()
    {
        SortDescending = !SortDescending;
        OnSortChanged();
    }

    private void OnSortChanged()
    {
        OnPropertyChanged(nameof(SortSummary));
        OnPropertyChanged(nameof(SortDirectionText));
        OnPropertyChanged(nameof(SortDirectionGlyph));
        OnPropertyChanged(nameof(NameSortGlyph));
        OnPropertyChanged(nameof(PlatformSortGlyph));
        OnPropertyChanged(nameof(SerialSortGlyph));
        OnPropertyChanged(nameof(ModelSortGlyph));
        OnPropertyChanged(nameof(UserSortGlyph));
        OnPropertyChanged(nameof(CategorySortGlyph));
        OnPropertyChanged(nameof(LastCheckInSortGlyph));
        ApplyFilter();
    }

    /// <summary>Chevron shown beside the active sort column's header; empty for the others.</summary>
    private string HeaderGlyph(DeviceSortField field) =>
        field != SortField ? string.Empty : SortDescending ? "" : "";

    /// <summary>Called when the page is shown: loads on first visit and after an action changed tenant data.</summary>
    public async Task EnsureCurrentAsync()
    {
        if (Session.Gateway is not null && !IsLoading && _loadedVersion != Session.DataVersion)
        {
            await RefreshAsync();
        }
    }

    /// <summary>Loads devices. Overlapping calls share the load already in progress (single flight).</summary>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    public Task RefreshAsync()
    {
        if (_loadTask is { IsCompleted: false })
        {
            return _loadTask;
        }

        _loadTask = LoadCoreAsync();
        return _loadTask;
    }

    private async Task LoadCoreAsync()
    {
        if (Session.Gateway is not { } gateway)
        {
            ErrorMessage = null;
            NotifyEmptyState();
            return;
        }

        IsLoading = true;
        ErrorMessage = null;
        LoadingText = "Loading devices…";
        var version = Session.DataVersion;
        try
        {
            var progress = new Progress<int>(n => LoadingText = $"Loading devices… {n:N0} so far");
            var devices = await gateway.ListManagedDevicesAsync(progress, CancellationToken.None);
            if (!ReferenceEquals(gateway, Session.Gateway))
            {
                return; // The connection changed while loading.
            }

            Load(devices);
            _loadedVersion = version;
            AppLog.DevicesLoaded(_logger, devices.Count);
        }
        catch (GraphRequestException ex)
        {
            ErrorMessage = $"{ex.Message} {ex.Remedy}";
            AppLog.DevicesLoadFailed(_logger, ex.Message);
        }
        catch (Exception ex) when (ex is HttpRequestException or AuthenticationFailedException or TaskCanceledException)
        {
            ErrorMessage = ex is TaskCanceledException ? "Loading devices timed out. Try again." : ex.Message;
            AppLog.DevicesLoadFailed(_logger, ex.GetType().Name);
        }
        finally
        {
            IsLoading = false;
            LoadingText = string.Empty;
            NotifyEmptyState();
        }
    }

    [RelayCommand]
    private void CloseDetails() => CurrentRow = null;

    [RelayCommand]
    private void SelectAllShown()
    {
        foreach (var row in Rows)
        {
            row.IsChecked = true;
        }
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void ClearSelection()
    {
        foreach (var row in _rows.Values)
        {
            row.IsChecked = false;
        }
    }

    [RelayCommand]
    private void ClearFilters()
    {
        _suspendFilter = true;
        foreach (var option in Facets.SelectMany(f => f.Options))
        {
            option.IsSelected = false;
        }

        SearchText = string.Empty;
        _suspendFilter = false;
        ApplyFilter();
    }

    [RelayCommand]
    private async Task ExportCsvAsync()
    {
        var csv = CsvWriter.Write(Rows.Select(r => r.Device), DeviceColumns);
        var path = await ExportWriter.SaveAsync(_dialogs, $"GraphPilot-devices-{DateTime.Now:yyyyMMdd-HHmm}.csv", "CSV (comma-separated values)", ".csv", csv);
        if (path is not null)
        {
            AppLog.FileSaved(_logger, "the device list");
        }
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void Sync() => OpenAction(BulkActionKind.Sync);

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void Rename() => OpenAction(BulkActionKind.Rename);

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void SetCategory() => OpenAction(BulkActionKind.SetCategory);

    public static IReadOnlyList<(string Header, Func<ManagedDeviceInfo, object?> Value)> DeviceColumns { get; } =
    [
        ("Device name", d => d.DeviceName),
        ("Serial number", d => d.SerialNumber),
        ("Platform", DeviceKinds.PlatformName),
        ("Device type", d => DeviceKinds.DisplayName(d.Kind)),
        ("OS version", d => d.OsVersion),
        ("Manufacturer", d => d.Manufacturer),
        ("Model", d => d.Model),
        ("Primary user", d => d.UserDisplayName),
        ("User principal name", d => d.UserPrincipalName),
        ("Category", d => d.DeviceCategoryDisplayName),
        ("Compliance", d => d.ComplianceState),
        ("Ownership", d => d.ManagedDeviceOwnerType),
        ("Supervised", d => d.IsSupervised),
        ("Last check-in", d => d.LastSyncDateTime),
        ("Enrolled", d => d.EnrolledDateTime),
        ("Intune device ID", d => d.Id),
        ("Entra device ID", d => d.AzureAdDeviceId),
    ];

    private void OpenAction(BulkActionKind kind)
    {
        var selected = _rows.Values.Where(r => r.IsChecked).Select(r => r.Device).ToList();
        if (selected.Count > 0)
        {
            _navigation.ShowAction(kind, selected);
        }
    }

    private void Load(IReadOnlyList<ManagedDeviceInfo> devices)
    {
        var keep = devices.Select(d => d.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var stale in _rows.Keys.Where(k => !keep.Contains(k)).ToList())
        {
            _rows[stale].PropertyChanged -= OnRowChanged;
            _rows.Remove(stale);
        }

        foreach (var device in devices)
        {
            if (_rows.TryGetValue(device.Id, out var row))
            {
                row.Update(device);
            }
            else
            {
                row = new DeviceRowViewModel(device);
                row.PropertyChanged += OnRowChanged;
                _rows[device.Id] = row;
            }
        }

        RebuildFacets();
        ApplyFilter();
        UpdateCheckedCount();
    }

    private void RebuildFacets()
    {
        var previous = Facets.ToDictionary(f => f.Kind, f => (IReadOnlySet<string>)f.Selected);
        var facets = DeviceQuery.BuildFacets(_rows.Values.Select(r => r.Device).ToList(), DateTimeOffset.Now);
        _suspendFilter = true;
        Facets.Clear();
        foreach (var facet in facets)
        {
            Facets.Add(new FacetGroupViewModel(facet, previous.GetValueOrDefault(facet.Kind, new HashSet<string>()), ApplyFilter)
            {
                IsExpanded = facet.Kind is FacetKind.Platform or FacetKind.DeviceType or FacetKind.Category or FacetKind.LastSync,
            });
        }

        _suspendFilter = false;
    }

    private void ApplyFilter()
    {
        if (_suspendFilter)
        {
            return;
        }

        var selections = Facets.ToDictionary(f => f.Kind, f => (IReadOnlySet<string>)f.Selected);
        var matches = DeviceQuery.Apply(_rows.Values.Select(r => r.Device), SearchText, selections, DateTimeOffset.Now);
        Rows = DeviceSorter.Sort(matches, SortField, SortDescending).Select(d => _rows[d.Id]).ToList();
        NotifyEmptyState();
    }

    private void NotifyEmptyState()
    {
        OnPropertyChanged(nameof(EmptyTitle));
        OnPropertyChanged(nameof(EmptyText));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(CountText));
    }

    private void OnRowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DeviceRowViewModel.IsChecked))
        {
            UpdateCheckedCount();
        }
    }

    private void UpdateCheckedCount() => CheckedCount = _rows.Values.Count(r => r.IsChecked);

    private async void OnSessionChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(Session.Gateway))
        {
            return;
        }

        foreach (var row in _rows.Values)
        {
            row.PropertyChanged -= OnRowChanged;
        }

        _rows.Clear();
        Facets.Clear();
        Rows = [];
        CurrentRow = null;
        _loadedVersion = -1;
        UpdateCheckedCount();
        if (Session.Gateway is null)
        {
            NotifyEmptyState();
            return;
        }

        // Event handler: never let an unexpected failure escape and terminate the process.
        try
        {
            await RefreshAsync();
        }
#pragma warning disable CA1031 // Reported in the UI and the log instead of crashing the app.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            ErrorMessage = $"Loading devices failed: {ex.Message}";
            AppLog.DevicesLoadFailed(_logger, ex.GetType().Name);
        }
    }
}
