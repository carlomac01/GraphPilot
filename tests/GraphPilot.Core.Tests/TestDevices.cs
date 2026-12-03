// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

using GraphPilot.Core.Actions;
using GraphPilot.Core.Models;

namespace GraphPilot.Core.Tests;

internal static class TestDevices
{
    public static NameTemplate Template(string text)
    {
        Assert.True(NameTemplate.TryParse(text, out var template, out var error), error);
        return template!;
    }

    public static ManagedDeviceInfo Windows(string name = "DESKTOP-ABC1234", string? serial = "0F12345ABCDE", string? upn = "1234@northbridge.example", string? category = null) => new()
    {
        Id = Guid.NewGuid().ToString(),
        DeviceName = name,
        SerialNumber = serial,
        OperatingSystem = "Windows",
        Model = "Surface Laptop, 7th Edition",
        UserPrincipalName = upn,
        DeviceCategoryDisplayName = category,
        ComplianceState = "compliant",
        ManagedDeviceOwnerType = "company",
        LastSyncDateTime = DateTimeOffset.UtcNow.AddHours(-2),
    };

    public static ManagedDeviceInfo Ipad(bool? supervised, string name = "iPad", string serial = "F9FDAAAA1111") => new()
    {
        Id = Guid.NewGuid().ToString(),
        DeviceName = name,
        SerialNumber = serial,
        OperatingSystem = "iOS",
        Model = "iPad (10th generation)",
        IsSupervised = supervised,
    };

    public static ManagedDeviceInfo Mac(string name = "MacBook Air", string serial = "FVFAAAA1111") => new()
    {
        Id = Guid.NewGuid().ToString(),
        DeviceName = name,
        SerialNumber = serial,
        OperatingSystem = "macOS",
    };
}
