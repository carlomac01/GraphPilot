// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

using GraphPilot.Presentation.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace GraphPilot.App;

/// <summary>
/// Functions used from x:Bind expressions. Generated x:Bind code skips a function when its argument is null, so these
/// take non-nullable values only; view models expose nullable state through non-null properties.
/// </summary>
public static class Converters
{
    public static Visibility VisibleIf(bool value) => value ? Visibility.Visible : Visibility.Collapsed;

    public static Visibility VisibleIfNot(bool value) => value ? Visibility.Collapsed : Visibility.Visible;

    public static Visibility VisibleIfBoth(bool first, bool second) => first && second ? Visibility.Visible : Visibility.Collapsed;

    public static Visibility VisibleIfText(string value) => string.IsNullOrEmpty(value) ? Visibility.Collapsed : Visibility.Visible;

    public static Visibility VisibleIfIndex(int selected, int index) => selected == index ? Visibility.Visible : Visibility.Collapsed;

    public static bool Not(bool value) => !value;

    public static InfoBarSeverity SeverityOf(StatusSeverity severity) => severity switch
    {
        StatusSeverity.Success => InfoBarSeverity.Success,
        StatusSeverity.Warning => InfoBarSeverity.Warning,
        StatusSeverity.Error => InfoBarSeverity.Error,
        _ => InfoBarSeverity.Informational,
    };

    /// <summary>A star-sized grid length, used to draw segmented progress bars from counts.</summary>
    public static GridLength Star(double value) => new(Math.Max(0, value), GridUnitType.Star);

    /// <summary>First progress segment: accent while requests are being sent, green once results are in.</summary>
    public static Brush DoneBrush(bool sending) =>
        (Brush)Application.Current.Resources[sending ? "AccentFillColorDefaultBrush" : "SystemFillColorSuccessBrush"];

    /// <summary>Theme brush for a status glyph.</summary>
    public static Brush BrushOf(StatusSeverity severity)
    {
        var key = severity switch
        {
            StatusSeverity.Success => "SystemFillColorSuccessBrush",
            StatusSeverity.Warning => "SystemFillColorCautionBrush",
            StatusSeverity.Error => "SystemFillColorCriticalBrush",
            _ => "TextFillColorTertiaryBrush",
        };
        return (Brush)Application.Current.Resources[key];
    }
}
