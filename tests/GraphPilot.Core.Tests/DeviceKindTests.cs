// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

using GraphPilot.Core.Graph;
using GraphPilot.Core.Models;
using GraphPilot.Core.Querying;
using GraphPilot.Presentation.ViewModels;

namespace GraphPilot.Core.Tests;

public class DeviceKindTests
{
    private static ManagedDeviceInfo Device(string? os, string? model, string? maker = null, string? version = null) => new()
    {
        Id = "1",
        DeviceName = "D",
        OperatingSystem = os,
        Model = model,
        Manufacturer = maker,
        OsVersion = version,
    };

    [Theory]
    [InlineData("Windows", "Surface Laptop, 7th Edition", null, DeviceKind.Laptop)]
    [InlineData("Windows", "Surface Laptop Studio 2", null, DeviceKind.Laptop)]
    [InlineData("Windows", "Surface Pro, 11th Edition", null, DeviceKind.Tablet)]
    [InlineData("Windows", "Surface Studio 2+", null, DeviceKind.Desktop)]
    [InlineData("Windows", "HP EliteBook 840 G10 Notebook PC", "HP", DeviceKind.Laptop)]
    [InlineData("Windows", "Latitude 5440", "Dell Inc.", DeviceKind.Laptop)]
    [InlineData("Windows", "Latitude 7230 Rugged Extreme Tablet", "Dell Inc.", DeviceKind.Tablet)]
    [InlineData("Windows", "OptiPlex 7010", "Dell Inc.", DeviceKind.Desktop)]
    [InlineData("Windows", "XPS 8960 Desktop", "Dell Inc.", DeviceKind.Desktop)]
    [InlineData("Windows", "HP EliteDesk 800 G6 Desktop Mini PC", "HP", DeviceKind.Desktop)]
    [InlineData("Windows", "ThinkCentre M70q Gen 4", "LENOVO", DeviceKind.Desktop)]
    [InlineData("Windows", "20XW0026US", "LENOVO", DeviceKind.Computer)]
    [InlineData("Windows", null, null, DeviceKind.Computer)]
    [InlineData("Windows", "Cloud PC Enterprise 2vCPU/8GB/128GB", "Microsoft Corporation", DeviceKind.CloudPc)]
    [InlineData("Windows", "Virtual Machine", "Microsoft Corporation", DeviceKind.VirtualMachine)]
    [InlineData("Windows", "VMware20,1", "VMware, Inc.", DeviceKind.VirtualMachine)]
    [InlineData("Windows", "HoloLens 2", "Microsoft Corporation", DeviceKind.Headset)]
    [InlineData("Windows", "Surface Hub 3", "Microsoft Corporation", DeviceKind.MeetingRoom)]
    [InlineData("iOS", "iPad (10th generation)", "Apple", DeviceKind.Tablet)]
    [InlineData("iPadOS", "iPad Pro 11-inch (M4)", "Apple", DeviceKind.Tablet)]
    [InlineData("iOS", "iPhone 15", "Apple", DeviceKind.Phone)]
    [InlineData("macOS", "MacBook Air (13-inch, M2, 2022)", "Apple", DeviceKind.Laptop)]
    [InlineData("macOS", "MacBookPro18,3", "Apple", DeviceKind.Laptop)]
    [InlineData("macOS", "iMac (24-inch, M3, 2023)", "Apple", DeviceKind.Desktop)]
    [InlineData("macOS", "Mac mini (M2, 2023)", "Apple", DeviceKind.Desktop)]
    [InlineData("macOS", "Mac14,2", "Apple", DeviceKind.Computer)]
    [InlineData("Android", "Galaxy Tab A9", "Samsung", DeviceKind.Tablet)]
    [InlineData("Android", "SM-X710", "samsung", DeviceKind.Tablet)]
    [InlineData("Android", "Pixel 8", "Google", DeviceKind.Phone)]
    [InlineData("Android", "TC52", "Zebra Technologies", DeviceKind.Phone)]
    [InlineData("Android", "Quest 3", "Oculus", DeviceKind.Headset)]
    [InlineData("Linux", "XPS 13 9340", "Dell Inc.", DeviceKind.Laptop)]
    [InlineData("Linux", "Precision 3680", "Dell Inc.", DeviceKind.Computer)]
    [InlineData(null, null, null, DeviceKind.Unknown)]
    public void KindComesFromTheModelAndOperatingSystem(string? os, string? model, string? maker, DeviceKind expected) =>
        Assert.Equal(expected, Device(os, model, maker).Kind);

    [Theory]
    [InlineData("Windows", "Surface Laptop", "10.0.26100.3194", "Windows 11")]
    [InlineData("Windows", "Surface Laptop", "10.0.22000.1", "Windows 11")]
    [InlineData("Windows", "OptiPlex 7010", "10.0.19045.5371", "Windows 10")]
    [InlineData("Windows", "OptiPlex 7010", null, "Windows")]
    [InlineData("Windows", "HoloLens 2", "10.0.22621.1399", "Windows Holographic")]
    [InlineData("iOS", "iPad (10th generation)", "18.3", "iPadOS 18")]
    [InlineData("iOS", "iPhone 15", "17.6.1", "iOS 17")]
    [InlineData("macOS", "MacBook Air", "15.3", "macOS 15")]
    [InlineData("Android", "Pixel 8", "15", "Android 15")]
    [InlineData("Linux", "XPS 13", "24.04", "Linux")]
    [InlineData("Ubuntu", "XPS 13", "24.04", "Linux")]
    [InlineData(null, null, null, "")]
    public void OsLabelNamesTheSystemAndMajorVersion(string? os, string? model, string? version, string expected) =>
        Assert.Equal(expected, DeviceKinds.OsLabel(Device(os, model, version: version)));

    [Fact]
    public void EveryKindHasANameAndAGlyphAndRoundTrips()
    {
        foreach (var kind in Enum.GetValues<DeviceKind>())
        {
            var name = DeviceKinds.DisplayName(kind);
            Assert.False(string.IsNullOrWhiteSpace(name));
            Assert.Equal(kind, DeviceKinds.FromDisplayName(name));
            Assert.Single(DeviceGlyphs.For(kind));
        }

        Assert.Equal(Enum.GetValues<DeviceKind>().Length, Enum.GetValues<DeviceKind>().Select(DeviceGlyphs.For).Distinct().Count());
        Assert.All(Enum.GetValues<FacetKind>(), k => Assert.Single(DeviceGlyphs.For(k)));
    }

    [Fact]
    public void DeviceTypeAndPlatformFiltersUseTheReadableNames()
    {
        var devices = new[]
        {
            Device("iOS", "iPad (10th generation)"),
            Device("iOS", "iPhone 15"),
            Device("Windows", "Surface Laptop"),
            Device("Linux", "XPS 13"),
        };

        var facets = DeviceQuery.BuildFacets(devices, DateTimeOffset.UtcNow);
        var platforms = facets.Single(f => f.Kind == FacetKind.Platform).Values.Select(v => v.Value).ToHashSet();
        var kinds = facets.Single(f => f.Kind == FacetKind.DeviceType).Values.Select(v => v.Value).ToHashSet();

        Assert.True(platforms.SetEquals(["iPadOS", "iOS", "Windows", "Linux"]), string.Join(", ", platforms));
        Assert.True(kinds.SetEquals(["Tablet", "Phone", "Laptop"]), string.Join(", ", kinds));

        var laptops = DeviceQuery.Apply(devices, null, new Dictionary<FacetKind, IReadOnlySet<string>> { [FacetKind.DeviceType] = new HashSet<string>(["Laptop"]) }, DateTimeOffset.UtcNow);
        Assert.Equal(["Surface Laptop", "XPS 13"], laptops.Select(d => d.Model));
    }

    [Fact]
    public async Task DemoTenantShowsEveryKindOfDevice()
    {
        var demo = new DemoIntuneGateway(latency: TimeSpan.Zero);
        var devices = await demo.ListManagedDevicesAsync(null, TestContext.Current.CancellationToken);

        var kinds = devices.Select(d => d.Kind).ToHashSet();
        Assert.True(kinds.SetEquals(Enum.GetValues<DeviceKind>().Where(k => k != DeviceKind.Unknown)), string.Join(", ", kinds));
        Assert.Contains(devices, d => DeviceKinds.PlatformName(d) == "Linux");
        Assert.Contains(devices, d => DeviceKinds.OsLabel(d) == "Windows 10");
    }
}
