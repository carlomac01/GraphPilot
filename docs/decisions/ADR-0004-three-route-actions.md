# ADR-0004: Plan-based actions with three execution routes

- Status: Accepted
- Date: 2026-12-02
- Decision owner: Project owner (approved recommended option)
- Supersedes: None

## Context
The owner asked for an "mgraph way or non-mgraph way" for every action, with clear guidance for the non-mgraph way, so nobody needs an autoclicker to approve hundreds of portal prompts.

## Decision
Every action is computed as a pure, reviewable `ActionPlan` (per device: current value, proposed value, Will change / No change / Blocked with reason). The same plan feeds three routes:
1. **Run in app**: `BulkExecutor` calls Microsoft Graph directly (4 concurrent requests, throttling retries, per-device results, cancellable, auth failure stops the run). Nothing runs until the user ticks "I have reviewed the preview".
2. **PowerShell**: `PowerShellScriptBuilder` emits a Microsoft Graph PowerShell script (only `Microsoft.Graph.Authentication` required) with `SupportsShouldProcess`, so `-WhatIf` works.
3. **Admin center**: `ManualGuide` gives navigation steps and honest limits, based on Microsoft Learn (verified 2026-12-02). Bulk device actions allow up to 100 devices; bulk rename supports only `{{serialnumber}}`/`{{rand:x}}` templates; there is no documented portal bulk method for device category.

## Consequences
- Positive: one source of truth; the preview is exactly what each route does; users learn when the portal is enough and when it isn't.
- Negative: manual guidance can drift from the portal UI; it must be re-verified against Microsoft Learn periodically.
- Security: generated scripts contain tenant device IDs and names, and the UI warns users to keep them private.

## Revisit conditions
Microsoft adds portal bulk category changes or richer rename templates, or Graph `$batch` support is added to the executor.
