// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text;

namespace GraphPilot.Core.Models;

/// <summary>What sort of device a managed device is: its form factor, as far as Intune's model and OS names tell.</summary>
public enum DeviceKind
{
    /// <summary>Not enough information to tell.</summary>
    Unknown,
    Desktop,
    Laptop,
    Tablet,
    Phone,

    /// <summary>A Windows 365 Cloud PC.</summary>
    CloudPc,
    VirtualMachine,

    /// <summary>A mixed-reality or VR headset, such as HoloLens or Meta Quest.</summary>
    Headset,

    /// <summary>A meeting-room device, such as Surface Hub or a Teams Rooms console.</summary>
    MeetingRoom,

    /// <summary>A Windows, Linux or Mac computer whose model doesn't say whether it is a desktop or a laptop.</summary>
    Computer,
}

/// <summary>
/// Works out a device's <see cref="DeviceKind"/> and a readable operating system label. Intune's device list has no
/// reliable form-factor field in Graph v1.0, so the kind comes from the model and OS names (for example "Surface Laptop",
/// "OptiPlex 7010", "iPad (10th generation)"). It is a best guess for display, sorting and filtering, never used for rules.
/// </summary>
public static class DeviceKinds
{
    /// <summary>Windows 11 starts at build 22000; earlier 10.0 builds are Windows 10.</summary>
    private const int FirstWindows11Build = 22000;

    private static readonly string[] CloudPcKeys = ["cloud pc", "cloudpc", "windows 365"];

    private static readonly string[] VirtualKeys =
        ["virtual machine", "virtual platform", "vmware", "virtualbox", " kvm ", " qemu", "hvm domu", "parallels", "google compute engine", " bochs "];

    private static readonly string[] VirtualMakers = ["vmware", "innotek", "qemu", "parallels", "xen"];

    private static readonly string[] HeadsetKeys = ["hololens", " quest ", "vision pro"];

    private static readonly string[] MeetingRoomKeys = ["surface hub", "thinksmart", "teams room", " room kit", " mtr "];

    private static readonly string[] WindowsTabletKeys = ["surface pro", "surface go", "tablet", " slate "];

    private static readonly string[] ClearlyDesktopKeys = ["desktop", "tower", "all in one", " aio ", "mini pc", " sff ", "small form factor"];

    private static readonly string[] LaptopKeys =
    [
        "laptop", "notebook", "book", "thinkpad", "latitude", " xps ", "ideapad", " yoga", "dragonfly", "spectre",
        "travelmate", " tecra", "portege", " gram ", " blade ", " swift ", " spin ", "x1 carbon", "precision mobile",
    ];

    private static readonly string[] DesktopKeys =
    [
        "optiplex", "prodesk", "elitedesk", "eliteone", "proone", "thinkcentre", "thinkstation", " nuc ", "imac", "mac mini",
        "macmini", "mac studio", "mac pro", "macpro", "surface studio", "workstation",
    ];

    private static readonly string[] AndroidTabletKeys = [" tab", "tablet", "pad", " sm t", " sm x", " sm p", " tb "];

    /// <summary>The device's kind, from its OS, model and manufacturer.</summary>
    public static DeviceKind Of(ManagedDeviceInfo device)
    {
        ArgumentNullException.ThrowIfNull(device);
        var model = Words(device.Model);
        var maker = Words(device.Manufacturer);
        var os = Words(device.OperatingSystem);

        if (HasAny(model, CloudPcKeys))
        {
            return DeviceKind.CloudPc;
        }

        if (HasAny(model, VirtualKeys) || HasAny(maker, VirtualMakers))
        {
            return DeviceKind.VirtualMachine;
        }

        if (HasAny(model, HeadsetKeys) || HasAny(os, ["holographic", "visionos"]))
        {
            return DeviceKind.Headset;
        }

        if (HasAny(model, MeetingRoomKeys) || HasAny(os, ["windows team"]))
        {
            return DeviceKind.MeetingRoom;
        }

        switch (device.Platform)
        {
            case DevicePlatform.IOS:
                return os.Contains("ipados", StringComparison.Ordinal) || model.TrimStart().StartsWith("ipad", StringComparison.Ordinal)
                    ? DeviceKind.Tablet
                    : DeviceKind.Phone;

            case DevicePlatform.Android:
                return HasAny(model, AndroidTabletKeys) ? DeviceKind.Tablet : DeviceKind.Phone;

            case DevicePlatform.MacOS:
                return model.Contains("macbook", StringComparison.Ordinal) ? DeviceKind.Laptop
                    : HasAny(model, DesktopKeys) ? DeviceKind.Desktop
                    : DeviceKind.Computer;
        }

        // Windows, Linux, ChromeOS and anything else: the model name decides.
        if (HasAny(model, WindowsTabletKeys))
        {
            return DeviceKind.Tablet;
        }

        if (HasAny(model, ClearlyDesktopKeys))
        {
            return DeviceKind.Desktop;
        }

        if (HasAny(model, LaptopKeys) || os.Contains("chrome", StringComparison.Ordinal))
        {
            return DeviceKind.Laptop;
        }

        if (HasAny(model, DesktopKeys))
        {
            return DeviceKind.Desktop;
        }

        return device.Platform == DevicePlatform.Windows || os.Contains("linux", StringComparison.Ordinal) || os.Contains("ubuntu", StringComparison.Ordinal)
            ? DeviceKind.Computer
            : DeviceKind.Unknown;
    }

    public static string DisplayName(DeviceKind kind) => kind switch
    {
        DeviceKind.Desktop => "Desktop",
        DeviceKind.Laptop => "Laptop",
        DeviceKind.Tablet => "Tablet",
        DeviceKind.Phone => "Phone",
        DeviceKind.CloudPc => "Cloud PC",
        DeviceKind.VirtualMachine => "Virtual machine",
        DeviceKind.Headset => "Headset",
        DeviceKind.MeetingRoom => "Meeting room",
        DeviceKind.Computer => "Computer",
        _ => "Other",
    };

    /// <summary>The kind whose <see cref="DisplayName"/> is <paramref name="name"/>, or <see cref="DeviceKind.Unknown"/>.</summary>
    public static DeviceKind FromDisplayName(string? name) =>
        Enum.GetValues<DeviceKind>().FirstOrDefault(k => string.Equals(DisplayName(k), name, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The operating system's name: Windows, Windows Server, macOS, iOS, iPadOS, Android, Linux, ChromeOS, or what
    /// Intune reports. iPads that Intune still reports as "iOS" are shown as iPadOS. Empty when Intune reports nothing.
    /// </summary>
    public static string PlatformName(ManagedDeviceInfo device)
    {
        ArgumentNullException.ThrowIfNull(device);
        var os = device.OperatingSystem?.Trim() ?? string.Empty;
        var lower = os.ToLowerInvariant();
        return device.Platform switch
        {
            DevicePlatform.Windows => lower.Contains("server", StringComparison.Ordinal) ? "Windows Server"
                : lower.Contains("holographic", StringComparison.Ordinal) || (device.Model?.Contains("HoloLens", StringComparison.OrdinalIgnoreCase) ?? false)
                    ? "Windows Holographic"
                : "Windows",
            DevicePlatform.MacOS => "macOS",
            DevicePlatform.IOS => lower == "ipados" || (device.Model?.TrimStart().StartsWith("iPad", StringComparison.OrdinalIgnoreCase) ?? false)
                ? "iPadOS"
                : "iOS",
            DevicePlatform.Android => "Android",
            _ => lower.Contains("linux", StringComparison.Ordinal) || lower.Contains("ubuntu", StringComparison.Ordinal) ? "Linux"
                : lower.Contains("chrome", StringComparison.Ordinal) ? "ChromeOS"
                : os,
        };
    }

    /// <summary>
    /// The platform with its major version, for example "Windows 11", "iPadOS 18" or "Android 14". Windows 10 and 11
    /// both report version 10.0, so they are told apart by build number. Linux versions are distribution-specific, so
    /// Linux and unrecognised systems show the name only.
    /// </summary>
    public static string OsLabel(ManagedDeviceInfo device)
    {
        ArgumentNullException.ThrowIfNull(device);
        var name = PlatformName(device);
        var version = device.OsVersion?.Trim() ?? string.Empty;
        var parts = version.Split('.', StringSplitOptions.TrimEntries);
        if (name == "Windows")
        {
            return parts.Length >= 3 && parts[0] == "10" && int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var build)
                ? build >= FirstWindows11Build ? "Windows 11" : "Windows 10"
                : name;
        }

        var hasMajor = parts.Length > 0 && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out _);
        return name is "macOS" or "iOS" or "iPadOS" or "Android" && hasMajor ? $"{name} {parts[0]}" : name;
    }

    /// <summary>Lower-case, with every run of punctuation turned into one space and a space at each end, so keys can match whole words.</summary>
    private static string Words(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(" ", value.Length + 2);
        foreach (var c in value.ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(c))
            {
                builder.Append(c);
            }
            else if (builder[^1] != ' ')
            {
                builder.Append(' ');
            }
        }

        if (builder[^1] != ' ')
        {
            builder.Append(' ');
        }

        return builder.ToString();
    }

    private static bool HasAny(string words, string[] keys) =>
        words.Length > 0 && keys.Any(k => words.Contains(k, StringComparison.Ordinal));
}
