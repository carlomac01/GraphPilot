# ADR-0002: Delegated authentication with the tenant's own app registration

- Status: Accepted
- Date: 2026-12-02
- Decision owner: Project owner (approved recommended option)
- Supersedes: None

## Context
Typical Intune automation scripts use app-only certificate authentication with tenant-wide application permissions. A distributable desktop app would then hold a credential that can change every device in the tenant, independent of who is using the PC.

## Options considered
1. **Delegated sign-in (MSAL, public client)**: actions run with the signed-in admin's Intune RBAC and MFA. Needs a one-time app registration by each tenant.
2. **App-only certificate**: unattended, but the app holds a powerful credential; a stolen PC or exported key gives tenant-wide access.
3. **Microsoft's first-party Graph PowerShell client ID**: avoids registration, but means impersonating another publisher's application identity. Rejected.

## Decision
Delegated MSAL authentication, system browser with loopback redirect `http://localhost`. The tenant admin registers their own public-client app. Read scopes (`User.Read`, `DeviceManagementManagedDevices.Read.All`) are requested at sign-in. `DeviceManagementManagedDevices.PrivilegedOperations.All` and `.ReadWrite.All` are requested incrementally, before the first action that needs them. The token cache is encrypted with DPAPI (MSAL Extensions).

## Consequences
- Positive: least privilege; no secrets stored; Intune RBAC scope tags respected; MFA and Conditional Access apply.
- Negative: each tenant must create an app registration (documented in-app and in `docs/INTUNE-CONNECTION-GUIDE.md`); no unattended runs.
- Security: GraphPilot never sees passwords. Tokens are cached per Windows user, and Disconnect removes them.

## Revisit conditions
The owner needs scheduled or unattended runs (add app-only as an opt-in advanced mode, with a threat model), or Windows broker (WAM) sign-in proves better for the target users.
