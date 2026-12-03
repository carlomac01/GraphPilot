// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

using GraphPilot.Core.Models;
using GraphPilot.Core.Querying;

namespace GraphPilot.Core.Tests;

public class SortingTests
{
    private static ManagedDeviceInfo Device(string name, string? serial = null, string? os = "Windows", string? osVersion = null,
        string? user = null, DateTimeOffset? lastSync = null, DateTimeOffset? enrolled = null, bool? supervised = null) => new()
    {
        Id = name,
        DeviceName = name,
        SerialNumber = serial,
        OperatingSystem = os,
        OsVersion = osVersion,
        UserDisplayName = user,
        LastSyncDateTime = lastSync,
        EnrolledDateTime = enrolled,
        IsSupervised = supervised,
    };

    private static string[] Names(IEnumerable<ManagedDeviceInfo> devices) => [.. devices.Select(d => d.DeviceName)];

    [Fact]
    public void NamesSortInNaturalOrderIgnoringCase()
    {
        var devices = new[] { Device("LT-10"), Device("lt-2"), Device("LT-1"), Device("Android_10"), Device("android_2") };

        Assert.Equal(["android_2", "Android_10", "LT-1", "lt-2", "LT-10"], Names(DeviceSorter.Sort(devices, DeviceSortField.Name, descending: false)));
        Assert.Equal(["LT-10", "lt-2", "LT-1", "Android_10", "android_2"], Names(DeviceSorter.Sort(devices, DeviceSortField.Name, descending: true)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DevicesWithoutAValueComeLastInBothDirections(bool descending)
    {
        var devices = new[] { Device("A", user: null), Device("B", user: "Zoe"), Device("C", user: " "), Device("D", user: "Alex") };

        var sorted = Names(DeviceSorter.Sort(devices, DeviceSortField.User, descending));

        Assert.Equal(descending ? ["B", "D"] : ["D", "B"], sorted[..2]);
        Assert.Equal(["A", "C"], sorted[2..]);
    }

    [Fact]
    public void LastCheckInSortsByDateWithNeverLast()
    {
        var now = DateTimeOffset.UtcNow;
        var devices = new[]
        {
            Device("Old", lastSync: now.AddDays(-9)),
            Device("Never", lastSync: DateTimeOffset.MinValue),
            Device("New", lastSync: now.AddMinutes(-5)),
            Device("Missing", lastSync: null),
        };

        Assert.Equal(["New", "Old", "Missing", "Never"], Names(DeviceSorter.Sort(devices, DeviceSortField.LastCheckIn, descending: true)));
        Assert.Equal(["Old", "New", "Missing", "Never"], Names(DeviceSorter.Sort(devices, DeviceSortField.LastCheckIn, descending: false)));
    }

    [Fact]
    public void OsVersionsCompareNumerically()
    {
        var devices = new[] { Device("A", osVersion: "10.0.26100.1"), Device("B", osVersion: "10.0.9200.0"), Device("C", osVersion: "17.6.1"), Device("D", os: "iOS", osVersion: "9.3") };

        Assert.Equal(["D", "B", "A", "C"], Names(DeviceSorter.Sort(devices, DeviceSortField.OsVersion, descending: false)));
    }

    [Fact]
    public void TiesAreBrokenByDeviceName()
    {
        var devices = new[] { Device("PC-3", serial: "X"), Device("PC-1", serial: "X"), Device("PC-2", serial: "A") };

        Assert.Equal(["PC-2", "PC-1", "PC-3"], Names(DeviceSorter.Sort(devices, DeviceSortField.Serial, descending: false)));
        Assert.Equal(["PC-1", "PC-3", "PC-2"], Names(DeviceSorter.Sort(devices, DeviceSortField.Serial, descending: true)));
    }

    [Fact]
    public void EveryFieldSortsWithoutErrorsAndHasALabel()
    {
        var now = DateTimeOffset.UtcNow;
        var devices = new[]
        {
            Device("A", "S1", "Windows", "10.0.1", "Alex", now, now, null),
            Device("B", null, "iOS", null, null, null, null, true),
            Device("C", "S2", null, "1.0", "Sam", now.AddDays(-1), null, false),
        };

        foreach (var field in DeviceSorter.Fields)
        {
            Assert.Equal(3, DeviceSorter.Sort(devices, field, descending: false).Count);
            Assert.Equal(3, DeviceSorter.Sort(devices, field, descending: true).Count);
            Assert.False(string.IsNullOrWhiteSpace(DeviceSorter.DisplayName(field)));
        }

        Assert.Equal(15, DeviceSorter.Fields.Count);
        Assert.Equal("newest first", DeviceSorter.DirectionText(DeviceSortField.Enrolled, descending: true));
        Assert.Equal("A to Z", DeviceSorter.DirectionText(DeviceSortField.Model, descending: false));
    }
}
