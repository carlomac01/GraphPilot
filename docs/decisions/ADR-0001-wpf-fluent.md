# ADR-0001: WPF with the built-in Fluent theme

- Status: Superseded by [ADR-0005](ADR-0005-winui3.md) on 2026-12-02
- Date: 2026-12-02
- Decision owner: Project owner (approved recommended option)
- Supersedes: None

## Context
GraphPilot is data-heavy: lists of hundreds or thousands of devices, filters, previews of bulk changes and result tables. It must look like a modern Windows 11 app, ship as a simple `.exe`, and build with the installed toolchain (.NET SDK 10.0.404 on Windows 11 Arm64, Visual Studio Community 2026, no extra workloads).

## Options considered
1. **WinUI 3 / Windows App SDK**: the most native Fluent look. But there is no built-in DataGrid (the Community Toolkit DataGrid is deprecated), it needs the Windows App SDK runtime or packaging, and unpackaged single-file distribution is awkward.
2. **WPF on .NET 10 with the Fluent theme**: a mature, virtualised DataGrid, the in-box Windows 11 Fluent styles (light/dark/high contrast), and single-file self-contained publishing. Microsoft still describes Fluent styling as "in progress".
3. **Windows Forms**: simplest, but weakest theming, data templating and accessibility story for this UI.

## Decision
WPF on `net10.0-windows`, merging `PresentationFramework.Fluent;component/Themes/Fluent.xaml` in `App.xaml`.

## Rationale
The DataGrid and distribution requirements outweigh WinUI 3's visual edge. Merging the Fluent resource dictionary (rather than `ThemeMode`) avoids the experimental-API diagnostic, and makes Fluent resources available to `StaticResource` lookups at load time.

## Consequences
- Positive: one dependency-free UI stack; Arm64 and x64; screen-reader support via WPF UI Automation.
- Negative: some Fluent control styles are incomplete in WPF; no Mica title bar; access-key underscores aren't rendered by the Fluent button template (avoid `_` in button text).
- Operational: the startup self-check logs any missing theme resource keys.

## Revisit conditions
WinUI 3 gains a supported DataGrid and simple unpackaged single-file deployment, or WPF Fluent support regresses.
