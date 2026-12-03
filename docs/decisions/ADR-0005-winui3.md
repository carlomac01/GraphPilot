# ADR-0005: WinUI 3, matching CombPilot

- Status: Accepted
- Date: 2026-12-02
- Decision owner: Project owner ("I want the UI/UX the exact same style [as CombPilot], alongside the settings options")
- Supersedes: [ADR-0001](ADR-0001-wpf-fluent.md)

## Context
After reviewing the first WPF build, the owner asked for GraphPilot to look and behave exactly like CombPilot, an existing app by the same author. CombPilot is WinUI 3 / Windows App SDK 2.6.5, unpackaged and self-contained, with Mica, a custom title bar, a `NavigationView` with About and Settings in the footer, Windows 11 Settings-style cards, InfoBars and an in-app document viewer.

## Decision
Rebuild the UI layer in WinUI 3 with the same structure and design tokens as CombPilot:
- `GraphPilot.App`: WinUI 3, `net10.0-windows10.0.19041.0`, Windows App SDK 2.6.5 self-contained, unpackaged, x64 + Arm64, Mica, custom title bar, `NavigationView`.
- `GraphPilot.Presentation` (new, `net10.0`): view models and UI service interfaces with no UI framework reference, so they're unit-tested.
- `GraphPilot.Core` unchanged.
- Settings page (theme, bulk-action preferences, connection, privacy and stored data) and About page (licences, notices, dependencies, privacy, disclaimer) follow CombPilot's layout.
- Bulk actions open as an in-app drill-in page with a `SelectorBar` for the three routes (replacing the WPF dialog window).
- Device lists use `ListView` rows with a header row (WinUI has no built-in DataGrid), plus a sort option.

## Consequences
- Positive: consistent look and feel across both apps; Mica and native Windows 11 controls; view models now testable (105 tests).
- Negative: no single-file .exe. Releases are a portable folder and zip (about 80 MB per architecture), like CombPilot.
- Licensing: the Windows App SDK is redistributed under **proprietary Microsoft licence terms** with distributor obligations (section 3(b)). The owner must accept this before any binary release (see `docs/DEPENDENCIES.md`, `THIRD-PARTY-NOTICES.md`).
- Provenance: window chrome, window services, the Markdown document viewer and the icon-generator approach are adapted from CombPilot (same author, Apache-2.0), noted in file headers.

## Revisit conditions
The Windows App SDK licence terms become unacceptable for distribution, or the owner wants a single-file executable.
