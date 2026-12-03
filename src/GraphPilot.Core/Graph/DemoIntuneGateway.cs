// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Net;
using GraphPilot.Core.Models;

namespace GraphPilot.Core.Graph;

/// <summary>
/// A deterministic, entirely synthetic Intune tenant used for demos, UI work and tests.
/// It never makes network calls. All names, serials and users are generated.
/// </summary>
public sealed class DemoIntuneGateway : IIntuneGateway
{
    public const string DemoDomain = "northbridge.example";

    /// <summary>The serial of a device that always fails rename, to demonstrate error handling.</summary>
    public const string FailingRenameSerial = "DEMOHYBRID01";

    private static readonly string[] FirstNames = ["Alex", "Sam", "Jordan", "Taylor", "Riley", "Casey", "Morgan", "Jamie", "Avery", "Quinn", "Harper", "Rowan"];
    private static readonly string[] LastNames = ["Nguyen", "Smith", "Patel", "Brown", "Wilson", "Chen", "Taylor", "Singh", "Walker", "Kelly", "Murphy", "Lee"];

    private readonly object _gate = new();
    private readonly List<ManagedDeviceInfo> _devices;
    private readonly List<DeviceCategory> _categories;
    private readonly Dictionary<string, List<DeviceActionStatus>> _actions = new(StringComparer.Ordinal);
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;
    private readonly TimeSpan _latency;

    public DemoIntuneGateway(int seed = 2025, DateTimeOffset? now = null, Func<TimeSpan, CancellationToken, Task>? delay = null, TimeSpan? latency = null)
    {
        _delay = delay ?? Task.Delay;
        _latency = latency ?? TimeSpan.FromMilliseconds(60);
        _categories =
        [
            new("6f1d5a52-0001-4c55-9a0e-000000000001", "Office laptops", "Head office laptops"),
            new("6f1d5a52-0001-4c55-9a0e-000000000002", "Sales laptops", "Sales team laptops"),
            new("6f1d5a52-0001-4c55-9a0e-000000000003", "Shared iPads", "Shared and assigned iPads"),
            new("6f1d5a52-0001-4c55-9a0e-000000000004", "Spare devices", "IT spare pool"),
        ];
        _devices = Generate(seed, now ?? DateTimeOffset.UtcNow);
    }

    public bool IsDemo => true;

    public Task<TenantInfo> GetOrganizationAsync(CancellationToken cancellationToken) =>
        Simulate(() => new TenantInfo("00000000-0000-4000-8000-00000000d3d0", "Northbridge Demo Co (synthetic data)", DemoDomain), cancellationToken);

    public Task<SignedInUser> GetSignedInUserAsync(CancellationToken cancellationToken) =>
        Simulate(() => new SignedInUser("00000000-0000-4000-8000-0000000000ad", "Demo Administrator", $"admin@{DemoDomain}"), cancellationToken);

    public Task<int> ProbeManagedDevicesAsync(CancellationToken cancellationToken) =>
        Simulate(() => { lock (_gate) { return Math.Min(1, _devices.Count); } }, cancellationToken);

    public async Task<IReadOnlyList<ManagedDeviceInfo>> ListManagedDevicesAsync(IProgress<int>? progress, CancellationToken cancellationToken)
    {
        List<ManagedDeviceInfo> snapshot;
        lock (_gate)
        {
            snapshot = [.. _devices];
        }

        // Simulate Graph paging so progress reporting is exercised.
        const int pageSize = 100;
        for (var loaded = pageSize; loaded < snapshot.Count + pageSize; loaded += pageSize)
        {
            await _delay(_latency, cancellationToken).ConfigureAwait(false);
            progress?.Report(Math.Min(loaded, snapshot.Count));
        }

        return snapshot;
    }

    public Task<IReadOnlyList<DeviceCategory>> ListDeviceCategoriesAsync(CancellationToken cancellationToken) =>
        Simulate<IReadOnlyList<DeviceCategory>>(
            () =>
            {
                lock (_gate)
                {
                    return [.. _categories.OrderBy(c => c.DisplayName, StringComparer.CurrentCultureIgnoreCase)];
                }
            },
            cancellationToken);

    /// <summary>Devices that haven't checked in for this long behave as offline in the demo: a sync stays pending.</summary>
    public static readonly TimeSpan OfflineAfter = TimeSpan.FromDays(30);

    public Task<DeviceStatus> GetDeviceStatusAsync(string managedDeviceId, CancellationToken cancellationToken) =>
        Simulate(
            () =>
            {
                lock (_gate)
                {
                    var device = _devices.FirstOrDefault(d => d.Id == managedDeviceId)
                        ?? throw new GraphRequestException(HttpStatusCode.NotFound, "ResourceNotFound", "Demo: device not found.", "demo-request");
                    return new DeviceStatus(device.Id, device.DeviceName, device.LastSyncDateTime, device.DeviceCategoryDisplayName,
                        _actions.TryGetValue(device.Id, out var actions) ? [.. actions] : []);
                }
            },
            cancellationToken);

    /// <summary>Online devices check in straight away; long-silent ("offline") ones keep a pending sync, as a real offline device would.</summary>
    public Task SyncDeviceAsync(string managedDeviceId, CancellationToken cancellationToken) =>
        Simulate(
            () => Update(managedDeviceId, d =>
            {
                var now = DateTimeOffset.UtcNow;
                var offline = d.LastSyncDateTime is not { } last || now - last > OfflineAfter;
                RecordAction(d.Id, "syncDevice", offline ? "pending" : "done", now);
                return offline ? d : d with { LastSyncDateTime = now.AddSeconds(1) };
            }),
            cancellationToken);

    public Task SetDeviceNameAsync(string managedDeviceId, string deviceName, CancellationToken cancellationToken) =>
        Simulate(
            () => Update(managedDeviceId, d =>
            {
                if (string.Equals(d.SerialNumber, FailingRenameSerial, StringComparison.Ordinal))
                {
                    throw new GraphRequestException(HttpStatusCode.BadRequest, "BadRequest", "Demo: hybrid Microsoft Entra joined devices can't be renamed from Intune.", "demo-request");
                }

                RecordAction(d.Id, "setDeviceName", "done", DateTimeOffset.UtcNow);
                return d with { DeviceName = deviceName };
            }),
            cancellationToken);

    public Task SetDeviceCategoryAsync(string managedDeviceId, string categoryId, CancellationToken cancellationToken) =>
        Simulate(
            () =>
            {
                DeviceCategory category;
                lock (_gate)
                {
                    category = FindCategory(categoryId);
                }

                return Update(managedDeviceId, d => d with { DeviceCategoryDisplayName = category.DisplayName });
            },
            cancellationToken);

    public Task<DeviceCategory> CreateDeviceCategoryAsync(string displayName, string? description, CancellationToken cancellationToken) =>
        Simulate(
            () =>
            {
                var category = new DeviceCategory(Guid.NewGuid().ToString("D"), displayName.Trim(), string.IsNullOrWhiteSpace(description) ? null : description.Trim());
                lock (_gate)
                {
                    _categories.Add(category);
                }

                return category;
            },
            cancellationToken);

    /// <summary>Devices reference categories by ID, so a rename shows on every device in the category.</summary>
    public Task UpdateDeviceCategoryAsync(string categoryId, string displayName, string? description, CancellationToken cancellationToken) =>
        Simulate(
            () =>
            {
                lock (_gate)
                {
                    var old = FindCategory(categoryId);
                    var renamed = old with { DisplayName = displayName.Trim(), Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim() };
                    _categories[_categories.IndexOf(old)] = renamed;
                    ReplaceCategoryName(old.DisplayName, renamed.DisplayName);
                }

                return true;
            },
            cancellationToken);

    /// <summary>Like Intune, devices in a deleted category become unassigned.</summary>
    public Task DeleteDeviceCategoryAsync(string categoryId, CancellationToken cancellationToken) =>
        Simulate(
            () =>
            {
                lock (_gate)
                {
                    var category = FindCategory(categoryId);
                    _categories.Remove(category);
                    ReplaceCategoryName(category.DisplayName, null);
                }

                return true;
            },
            cancellationToken);

    /// <summary>Caller holds the lock. Keeps the latest result per action, like Intune's device action status.</summary>
    private void RecordAction(string deviceId, string action, string state, DateTimeOffset at)
    {
        if (!_actions.TryGetValue(deviceId, out var list))
        {
            _actions[deviceId] = list = [];
        }

        list.RemoveAll(a => a.ActionName == action);
        list.Add(new DeviceActionStatus(action, state, at, at));
    }

    /// <summary>Caller holds the lock.</summary>
    private DeviceCategory FindCategory(string categoryId) =>
        _categories.FirstOrDefault(c => c.Id == categoryId)
        ?? throw new GraphRequestException(HttpStatusCode.NotFound, "ResourceNotFound", "Demo: device category not found.", "demo-request");

    /// <summary>Caller holds the lock.</summary>
    private void ReplaceCategoryName(string oldName, string? newName)
    {
        for (var i = 0; i < _devices.Count; i++)
        {
            if (string.Equals(_devices[i].DeviceCategoryDisplayName, oldName, StringComparison.Ordinal))
            {
                _devices[i] = _devices[i] with { DeviceCategoryDisplayName = newName };
            }
        }
    }

    private bool Update(string id, Func<ManagedDeviceInfo, ManagedDeviceInfo> change)
    {
        lock (_gate)
        {
            var index = _devices.FindIndex(d => d.Id == id);
            if (index < 0)
            {
                throw new GraphRequestException(HttpStatusCode.NotFound, "ResourceNotFound", "Demo: device not found.", "demo-request");
            }

            _devices[index] = change(_devices[index]);
            return true;
        }
    }

    private async Task<T> Simulate<T>(Func<T> operation, CancellationToken cancellationToken)
    {
        await _delay(_latency, cancellationToken).ConfigureAwait(false);
        return operation();
    }

    private static List<ManagedDeviceInfo> Generate(int seed, DateTimeOffset now)
    {
        var random = new Random(seed);
        var devices = new List<ManagedDeviceInfo>();
        var userNumber = 1000;

        ManagedDeviceInfo Make(string os, string osVersion, string manufacturer, string model, string serial, string name, string? category, bool numberedUser, bool? supervised, string owner = "company")
        {
            var first = FirstNames[random.Next(FirstNames.Length)];
            var last = LastNames[random.Next(LastNames.Length)];
            var hasUser = random.NextDouble() > 0.08;
            var upn = numberedUser ? $"{userNumber++}@{DemoDomain}" : $"{first.ToLowerInvariant()}.{last.ToLowerInvariant()}@{DemoDomain}";
            var syncAgeHours = random.NextDouble() switch
            {
                < 0.35 => random.Next(0, 12),
                < 0.75 => random.Next(24, 24 * 7),
                < 0.92 => random.Next(24 * 8, 24 * 30),
                _ => random.Next(24 * 31, 24 * 120),
            };
            var compliance = random.NextDouble() switch
            {
                < 0.82 => "compliant",
                < 0.94 => "noncompliant",
                _ => "unknown",
            };

            return new ManagedDeviceInfo
            {
                Id = DeterministicGuid(random).ToString("D"),
                DeviceName = name,
                SerialNumber = serial,
                OperatingSystem = os,
                OsVersion = osVersion,
                Manufacturer = manufacturer,
                Model = model,
                UserPrincipalName = hasUser ? upn : null,
                UserDisplayName = hasUser ? $"{first} {last}" : null,
                DeviceCategoryDisplayName = category,
                ComplianceState = compliance,
                ManagedDeviceOwnerType = owner,
                LastSyncDateTime = now.AddHours(-syncAgeHours).AddMinutes(-random.Next(60)),
                EnrolledDateTime = now.AddDays(-random.Next(30, 900)),
                IsSupervised = supervised,
                AzureAdDeviceId = DeterministicGuid(random).ToString("D"),
            };
        }

        string Serial(string prefix, int length)
        {
            const string alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ0123456789";
            var chars = new char[length];
            for (var i = 0; i < length; i++)
            {
                chars[i] = alphabet[random.Next(alphabet.Length)];
            }

            return prefix + new string(chars);
        }

        // Sales team Windows laptops: about half still have their factory names.
        for (var i = 0; i < 120; i++)
        {
            var serial = Serial("0F", 10);
            var name = random.NextDouble() < 0.5 ? $"DESKTOP-{Serial(string.Empty, 7)}" : $"LT-25{serial[4..]}";
            devices.Add(Make("Windows", "10.0.26100." + random.Next(2000, 4500).ToString(CultureInfo.InvariantCulture), "Microsoft Corporation", "Surface Laptop, 7th Edition", serial, name,
                random.NextDouble() < 0.9 ? "Sales laptops" : null, numberedUser: true, supervised: null));
        }

        // Head office Windows laptops.
        for (var i = 0; i < 45; i++)
        {
            var serial = Serial("0F", 10);
            devices.Add(Make("Windows", "10.0.26100." + random.Next(2000, 4500).ToString(CultureInfo.InvariantCulture), "Microsoft Corporation",
                random.NextDouble() < 0.7 ? "Surface Laptop, 7th Edition" : "Surface Pro, 11th Edition", serial,
                random.NextDouble() < 0.4 ? $"DESKTOP-{Serial(string.Empty, 7)}" : $"OF-25{serial[4..]}",
                random.NextDouble() < 0.6 ? "Office laptops" : null, numberedUser: false, supervised: null));
        }

        // The device that demonstrates a failed rename.
        devices.Add(Make("Windows", "10.0.22631.4890", "Dell Inc.", "OptiPlex 7010", FailingRenameSerial, "KIOSK-PC-01", null, numberedUser: false, supervised: null));

        // iPads.
        for (var i = 0; i < 60; i++)
        {
            devices.Add(Make("iOS", "18." + random.Next(0, 6).ToString(CultureInfo.InvariantCulture), "Apple", "iPad (10th generation)", Serial("F9FD", 8),
                "iPad", random.NextDouble() < 0.7 ? "Shared iPads" : null, numberedUser: true, supervised: random.NextDouble() < 0.85));
        }

        // Spare Macs.
        for (var i = 0; i < 18; i++)
        {
            devices.Add(Make("macOS", "15." + random.Next(0, 7).ToString(CultureInfo.InvariantCulture), "Apple", "MacBook Air (13-inch, M2, 2022)", Serial("FVF", 9),
                i < 10 ? $"Spare Laptop {i + 1:00}" : "MacBook Air", "Spare devices", numberedUser: false, supervised: null));
        }

        // A few Android devices.
        for (var i = 0; i < 6; i++)
        {
            devices.Add(Make("Android", "14", "Samsung", "Galaxy Tab A9", Serial("R9", 9), $"Android_{i + 1}", null, numberedUser: false, supervised: null, owner: i < 4 ? "company" : "personal"));
        }

        // Other kinds of device, added after the groups above so those keep the same generated values.
        for (var i = 0; i < 8; i++)
        {
            devices.Add(Make("iOS", "18." + random.Next(0, 6).ToString(CultureInfo.InvariantCulture), "Apple", i < 5 ? "iPhone 15" : "iPhone 16", Serial("G6T", 9),
                "iPhone", null, numberedUser: false, supervised: true));
        }

        for (var i = 0; i < 6; i++)
        {
            devices.Add(Make("Android", "15", "Google", "Pixel 8", Serial("3B", 10), $"Android_{i + 7}", null, numberedUser: false, supervised: null, owner: i < 4 ? "company" : "personal"));
        }

        for (var i = 0; i < 4; i++)
        {
            devices.Add(Make("Windows", "10.0.26100." + random.Next(2000, 4500).ToString(CultureInfo.InvariantCulture), "Microsoft Corporation",
                "Cloud PC Enterprise 2vCPU/8GB/128GB", Serial("CPC", 9), $"CPC-NB-{Serial(string.Empty, 5)}", null, numberedUser: false, supervised: null));
        }

        for (var i = 0; i < 2; i++)
        {
            devices.Add(Make("Linux", "24.04", "Dell Inc.", "XPS 13 9340", Serial("DL", 7), $"DEV-LNX-{i + 1:00}", null, numberedUser: false, supervised: null));
        }

        devices.Add(Make("Windows", "10.0.22631.4890", "Microsoft Corporation", "Surface Hub 3", Serial("0H", 10), "HUB-BOARDROOM", null, numberedUser: false, supervised: null));
        devices.Add(Make("Windows", "10.0.22621.1399", "Microsoft Corporation", "HoloLens 2", Serial("0K", 10), "HL2-DESIGN-01", null, numberedUser: false, supervised: null));
        devices.Add(Make("Android", "12", "Oculus", "Quest 3", Serial("2G", 12), "QUEST-TRAINING-01", null, numberedUser: false, supervised: null));
        devices.Add(Make("macOS", "15.3", "Apple", "Mac mini (M2, 2023)", Serial("H2W", 9), "MAC-MINI-01", null, numberedUser: false, supervised: null));
        devices.Add(Make("Windows", "10.0.26100.3194", "Microsoft Corporation", "Virtual Machine", Serial("VM", 10), "TEST-VM-01", null, numberedUser: false, supervised: null));
        devices.Add(Make("Windows", "10.0.19045.5371", "HP", "HP EliteDesk 800 G6 Desktop Mini PC", Serial("CZC", 7), "RECEPTION-PC", null, numberedUser: false, supervised: null));

        // Lenovo reports a machine-type code as the model, so the app can't tell desktop from laptop: shown as "Computer".
        devices.Add(Make("Windows", "10.0.26100.3194", "LENOVO", "21HD003MUS", Serial("PF", 6), "BUILD-PC-01", null, numberedUser: false, supervised: null));

        return devices;
    }

    private static Guid DeterministicGuid(Random random)
    {
        var bytes = new byte[16];
        random.NextBytes(bytes);
        bytes[7] = (byte)((bytes[7] & 0x0F) | 0x40); // version 4 layout
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);
        return new Guid(bytes);
    }
}
