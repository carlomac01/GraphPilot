# Feature spec — Milestone 1: Connect, explore, bulk actions

Status: Implemented locally; verified against the demo tenant on 2026-12-02. Not yet verified against a live tenant.

## User problem
Replace edit-and-run PowerShell scripts for sync, rename and category changes with a safe, previewable workflow that never needs per-device clicking.

## Acceptance criteria
| # | Criterion | Evidence |
|---|---|---|
| 1 | Invalid tenant/client IDs are rejected locally, with a clear message | UI run: error banner for `not-a-guid`; `ConnectionSettingsTests` |
| 2 | After connecting, a checklist shows tenant, account, device read, category read and the two action permissions, each with a remedy | UI run (demo); `DiagnosticsTests` |
| 3 | Demo tenant with about 275 synthetic devices, no network | `DemoIntuneGateway`; UI runs |
| 4 | Devices load with progress; facets come from loaded data; search and filters combine (OR within, AND across) | UI run (166 Windows of 250); `DeviceQueryTests` |
| 5 | Rename by template or serial list; platform rules applied; unchanged devices skipped; duplicates blocked on Windows | UI run (103 change, 63 skip); `ActionPlannerTests`, `DeviceNameRulesTests` |
| 6 | Set category skips devices already in the category | UI run (18 changed; facets updated after refresh) |
| 7 | Sync runs for all selected devices | UI run (60/60) |
| 8 | Nothing executes without ticking "I have reviewed…" | UI run; `CanRun` guard |
| 9 | One device failing (error or timeout) doesn't stop the others; results are exportable | UI run (102 ok, 1 failed); `BulkExecutorTests`, `ExecutorResilienceTests` |
| 10 | PowerShell tab produces an injection-safe script with `-WhatIf` | `PowerShellScriptBuilderTests`; UI run |
| 11 | Admin-center tab gives accurate steps and limits (100-device cap, template limits, no bulk category) | `ManualGuideTests`; UI run |

## Out of scope
Remove primary user, reports, OneDrive, Entra attributes, app-only auth (see `docs/ROADMAP.md`).

## Risks
- `setDeviceName` is a Graph beta API and may change.
- Large tenants: devices load fully into memory (fine for thousands, untested at 50k+).
- Manual guidance can drift from the portal UI.
