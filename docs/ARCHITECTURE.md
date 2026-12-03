# Architecture Overview — GraphPilot

## Technology decisions
| Concern | Decision | Rationale | Status |
|---|---|---|---|
| UI framework | WinUI 3 / Windows App SDK 2.6.5, unpackaged, self-contained | Same look and structure as CombPilot (same author) | Accepted, ADR-0005 (supersedes ADR-0001 WPF) |
| .NET target | Core/Presentation `net10.0`; App `net10.0-windows10.0.19041.0`; SDK pinned 10.0.404 (`rollForward: latestFeature`) | Current LTS (support ends 14 Nov 2028) | Accepted |
| Authentication | Delegated MSAL, system browser, the tenant's own app registration | Least privilege; no stored secrets | Accepted, ADR-0002 |
| Graph access | Small typed HTTP client, no Graph SDK | Seven endpoints; avoids very large SDK packages | Accepted, ADR-0003 |
| Execution routes | One plan → run in app / PowerShell script / admin-center steps | Owner requirement; consistency | Accepted, ADR-0004 |
| MVVM | CommunityToolkit.Mvvm in a UI-free Presentation project; `x:Bind` in views | Testable view models | Accepted |
| Packages | Central package management (`Directory.Packages.props`) | Matches CombPilot; one place to audit versions | Accepted |
| Persistence | `settings.json` (theme, tenant/client IDs, bulk-action preferences), MSAL cache (DPAPI), daily logs | Nothing sensitive in plain text | Accepted |
| Packaging | Portable self-contained folder + zip per architecture, SHA-256 checksums (`scripts/publish.ps1`) | WinUI 3 can't be single-file; mirrors CombPilot | Interim; MSIX and signing later |

## Solution structure
```text
GraphPilot.slnx
├── src/GraphPilot.Core          (net10.0) Graph client, auth, demo tenant, querying, planning, execution,
│                                 script/manual/CSV generation, settings store, app paths
├── src/GraphPilot.Presentation  (net10.0) view models + UI service interfaces (dialogs, shell, clipboard,
│                                 theme, navigation), Session, activity log + logger provider
├── src/GraphPilot.App           (WinUI 3) MainWindow (Mica, title bar, NavigationView), pages, window services,
│                                 Markdown document viewer, converters, composition root
├── tests/GraphPilot.Core.Tests  (xUnit v3 on Microsoft.Testing.Platform) Core + Presentation tests
└── tools/AssetGenerator         Generates the original app icon (not shipped)
```

## Dependency direction
`App → Presentation → Core`. Neither Core nor Presentation references a UI framework; the App implements the Presentation service interfaces (`IDialogService`, `IShellService`, `IClipboardService`, `IThemeService`, `INavigationService`).

## Navigation
`NavigationView` items: **Connection**, **Devices**, **Categories**, **Tasks**, **Activity**; footer: **About**, **Settings**. Drill-in pages: **Action** (from Devices for a new action, or from Tasks to reopen one; its view model lives on in `TaskHistory` once run, so leaving never stops a run or status checks) and **Document** (from About, renders shipped Markdown/text). Pages are cached (`NavigationCacheMode=Required`) except Action and Document, which get a fresh view model each time.

## Key flows
```text
Connection:  ConnectionViewModel → Session.ConnectAsync → MsalAuthService (read scopes)
             → GraphIntuneGateway → ConnectionDiagnostics.RunAsync → checklist
Explore:     DevicesViewModel (single-flight load) → IIntuneGateway.ListManagedDevicesAsync → DeviceQuery facets/filter, DeviceSorter sort, DeviceKinds device type and OS label (model/OS-name heuristics, display only)
Act:         ActionViewModel.LoadAsync → ActionPlanner (pure) → ActionPlan
               ├─ Run in app:   Session.EnsureScopesAsync (consent once) → BulkExecutor (concurrency from Settings)
               │                → Session.MarkDataChanged → Devices reloads when shown again
               ├─ PowerShell:   PowerShellScriptBuilder.Build(plan)
               └─ Admin center: ManualGuide.For(plan)
Verify:      ActionViewModel.CheckStatus → IIntuneGateway.GetDeviceStatusAsync per accepted device (read scope, bounded
             concurrency) → ActionVerifier.Evaluate (pure; request time from BulkExecutor, 1-minute clock allowance)
             → per-row status; automatic loop every minute, started after each run (and by Check status while devices wait), max 30 minutes, stops when all final or when the task is removed.
Categories:  CategoriesViewModel → IIntuneGateway.List/Create/Update/DeleteDeviceCategoryAsync (ReadWrite scope, consent once)
             → device counts from DevicesViewModel data → Session.MarkDataChanged (devices reload: names changed)
             Creates are not retried after server errors (could duplicate); DeviceCategoryRules validates names.
Layout:      Pages use AdaptiveTrigger visual states: below ~1100–1200 px side panes collapse (filters flyout, overlay
             details, stacked action panels, page scrolling); CommandBars overflow into "More"; tables keep a minimum
             width and scroll sideways (Views/TableLayout).
```

## Error handling and logging
- `GraphHttpClient` retries 429/502/503/504 (honours `Retry-After`, exponential backoff, five attempts) and maps failures to `GraphRequestException` with a remedy and the Graph request ID.
- Sign-in failures become `AuthenticationFailedException`; an auth failure stops a bulk run instead of re-prompting.
- `BulkExecutor` converts any per-device exception (including HttpClient timeouts) into a failed result, so a run always ends with a complete report.
- XAML unhandled exceptions are logged and shown in a ContentDialog; the app keeps running. Closing the window during a run asks first, then stops the run.
- Logs: source-generated `LoggerMessage`; `LogSanitizer` redacts e-mail-like values and flattens line breaks. Daily files, kept 14 days, plus the in-app Activity page.

## Security and privacy boundaries
- **Microsoft Graph responses:** narrow DTOs. `@odata.nextLink` is followed only if it is HTTPS on `graph.microsoft.com`. Redirects are disabled on the shared `HttpClient`.
- **User input:** tenant/client IDs validated; Graph object IDs must parse as GUIDs; device names validated per platform.
- **Generated artifacts:** PowerShell values single-quoted with all quote variants doubled; CSV formula-injection protection.
- **Untrusted files:** `settings.json` is size-limited, deserialised with source-generated JSON and sanitised (enums, ranges, IDs); written atomically. Shipped documents shown in-app are size-limited, and raw HTML in Markdown is never rendered.
- **Least privilege:** read scopes at sign-in; write scopes requested on first use. Runs `asInvoker`. Cached accounts are reused only for the matching tenant. Only allow-listed Microsoft HTTPS URLs are opened.

## Deployment and updates
Unsigned portable folders/zips with SHA-256 checksums. Licence notices for .NET, the Windows App SDK and WebView2 are copied into `licenses/` in every build. No auto-update. MSIX packaging and code signing are on the roadmap.

## Related decisions
- [ADR-0001 WPF with Fluent theme](decisions/ADR-0001-wpf-fluent.md) (superseded)
- [ADR-0002 Delegated authentication](decisions/ADR-0002-delegated-auth.md)
- [ADR-0003 Lightweight Graph client](decisions/ADR-0003-lightweight-graph-client.md)
- [ADR-0004 Plan-based three-route actions](decisions/ADR-0004-three-route-actions.md)
- [ADR-0005 WinUI 3, matching CombPilot](decisions/ADR-0005-winui3.md)
