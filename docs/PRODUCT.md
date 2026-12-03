| FR-013 | Task history for the session | Every run is listed on the Tasks page (newest first) with a segmented progress bar, state, start time and tenant; Open restores the results; runs and checks continue in the background; checks only against the tenant the task ran in; in memory only |
| FR-012 | Check whether an action reached the devices | After a run, Check status re-reads accepted devices (read scope only) and shows Confirmed / Waiting / Failed / Not in Intune / Couldn't check with the evidence (times, Intune device action status) and next steps; automatic check every minute after each run, up to 30 minutes, with an in-app explanation of why it is once a minute; filter to unconfirmed; status in results CSV |
| FR-010 | Manage device categories | Create, rename, delete; names validated (no duplicates); device count per category; rename and delete confirmed with a dynamic-group warning; PowerShell and admin-center equivalents shown |
| FR-011 | Usable at any window size | From the minimum window size (640×560) up, no control is clipped: commands overflow into a "More" menu, side panes collapse, tables scroll sideways, action pages scroll |
# Product Brief — GraphPilot

> Status: Accepted for milestone 1 (decisions recorded 2026-12-02). "GraphPilot" is a working name, pending a trademark search.

## One-sentence description
A Windows desktop app that turns the everyday Microsoft Graph PowerShell work of an Intune administrator (querying devices, syncing, renaming, re-categorising) into a safe, previewable, point-and-click workflow.

## Problem and opportunity
Intune admins keep folders of one-off `Microsoft.Graph` PowerShell scripts with hardcoded tenant IDs, certificate thumbprints, category names and serial lists. Each run means editing a script, re-reading what it does and hoping the filter is right. The Intune admin center has some bulk actions, but they are capped at 100 devices and support only simple naming templates. Some changes (device category) have no bulk option at all, which pushes people to per-device clicking, even autoclickers.

## Intended users
Intune / Microsoft Endpoint administrators (IT teams in small and mid-sized organisations first), comfortable with Intune concepts but not necessarily with PowerShell.

## Goals
- Prove the connection works before anything else: sign in, then run read-only diagnostics with plain-language fixes.
- Query first, then act: build filters from what is actually in the tenant (platforms, categories, models, ownership, compliance, check-in age).
- Every action follows preview → confirm → execute → per-device results, and offers three routes:
  1. **Run in app**: directly via Microsoft Graph, no per-device prompts.
  2. **PowerShell**: a reviewable Microsoft Graph PowerShell script (`-WhatIf` supported).
  3. **Admin center**: accurate manual steps, with honest limits (100-device cap, template limits, no bulk category change).
- Work fully offline against a synthetic **demo tenant** for learning and testing.

## Non-goals (for now)
- App-only/certificate authentication, unattended or scheduled runs.
- Destructive actions (wipe, retire, delete, remove primary user).
- Entra ID identity reports, Teams/OneDrive administration (see roadmap).
- Telemetry, cloud services or any server operated for GraphPilot.

## Functional requirements (milestone 1)
| ID | Requirement | Acceptance criteria |
|---|---|---|
| FR-001 | Delegated sign-in with the tenant's own app registration | Tenant + client ID validated locally; system-browser sign-in; clear errors for common Entra failures |
| FR-002 | Connection diagnostics | Six checks (tenant, account, device read, category read, two action permissions) with pass/warn/fail and a remedy |
| FR-003 | Demo tenant | ~275 synthetic devices of every kind (laptops, desktops, tablets, phones, Cloud PCs, Linux, headsets, meeting-room devices); all features usable; no network calls |
| FR-004 | Device explorer | Paged load with progress; search; facets built from loaded data; details pane; CSV export; a device-type symbol (from model and OS names) and an OS name-and-version tag per device; OS shown by name, never by brand logo |
| FR-005 | Bulk sync | Preview, confirm, execute, results |
| FR-006 | Bulk rename | Template tokens (`{serial}`, `{serial:-N}`, `{serial:N+}`, `{serial:N}`, `{user}`, `{seq:N}`) or pasted serial→name list; platform name rules; duplicates flagged |
| FR-007 | Bulk set category | Category list read from tenant; devices already in the category skipped |
| FR-008 | Three execution routes per action | Script and manual guidance generated from the same plan |
| FR-009 | Results | Per-device outcome; one failure doesn't stop others; throttling retried; export results CSV |

## Quality requirements
- Windows 10/11 (x64 and Arm64), per .NET 10 desktop support. Tested locally: Windows 11 Arm64 only.
- WinUI 3 with Mica, matching CombPilot (same author); theme follows Windows or is chosen in Settings; keyboard and screen-reader accessible names; high-DPI (PerMonitorV2).
- Runs as the standard user (manifest `asInvoker`); no admin rights.

## Data and privacy
See `PRIVACY.md`. Summary: data stays on the PC; network traffic only to Microsoft Entra ID and Microsoft Graph; no telemetry; DPAPI-encrypted token cache; 14-day local logs.

## Constraints and assumptions
- C#/.NET only; .NET 10 LTS; WinUI 3 / Windows App SDK (ADR-0005, superseding the WPF choice in ADR-0001).
- Milestone 1 is verified against the demo tenant; sign-in and the connection checks have also been run against a personal test tenant.
- `setDeviceName` exists only on the Graph **beta** endpoint.

## Open questions (owner)
- Final product name and trademark search.
- Whether certificate (app-only) auth is wanted later.

## Success criteria
- An admin can connect, see "connected and working", find a device set and apply a rename or category change to hundreds of devices with one confirmation and no autoclicker.
- An admin can retire most of their one-off PowerShell scripts for sync, rename and category work.
