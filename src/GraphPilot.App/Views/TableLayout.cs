// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace GraphPilot.App.Views;

/// <summary>
/// Keeps a table (header row plus list) readable in narrow windows: it fills the available width, but never gets
/// narrower than its minimum; below that the surrounding horizontal ScrollViewer scrolls instead of squashing columns.
/// </summary>
/// <remarks>
/// The table needs an explicit width: inside a horizontally scrolling ScrollViewer it would otherwise be measured
/// with infinite width, and star-sized columns would size each row differently.
/// </remarks>
internal static class TableLayout
{
    public static void Fit(ScrollViewer scroller, FrameworkElement table, double minWidth)
    {
        ArgumentNullException.ThrowIfNull(scroller);
        ArgumentNullException.ThrowIfNull(table);
        scroller.SizeChanged += (_, e) => table.Width = Math.Max(minWidth, e.NewSize.Width);
    }
}
