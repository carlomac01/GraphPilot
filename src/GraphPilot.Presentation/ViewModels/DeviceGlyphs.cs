// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

using GraphPilot.Core.Models;
using GraphPilot.Core.Querying;

namespace GraphPilot.Presentation.ViewModels;

/// <summary>
/// Segoe Fluent Icons glyphs for device kinds and filter groups. The font ships with Windows 11 and is the one the
/// rest of the app's icons use, so these match the app's theme. Operating systems are shown by name, never by logo.
/// </summary>
public static class DeviceGlyphs
{
    public static string For(DeviceKind kind) => kind switch
    {
        DeviceKind.Desktop => "",        // tower and monitor
        DeviceKind.Laptop => "",
        DeviceKind.Tablet => "",
        DeviceKind.Phone => "",
        DeviceKind.CloudPc => "",        // device with a cloud
        DeviceKind.VirtualMachine => "", // cube
        DeviceKind.Headset => "",
        DeviceKind.MeetingRoom => "",    // screen with a person
        DeviceKind.Computer => "",       // monitor
        _ => "",                         // devices
    };

    /// <summary>Glyph for a filter group's heading.</summary>
    public static string For(FacetKind kind) => kind switch
    {
        FacetKind.Platform => "",   // windows
        FacetKind.DeviceType => "", // devices
        FacetKind.Category => "",   // tag, as on the Categories page
        FacetKind.Model => "",      // circuit board
        FacetKind.Ownership => "",  // person
        FacetKind.Compliance => "", // shield
        FacetKind.LastSync => "",   // clock
        _ => string.Empty,
    };
}
