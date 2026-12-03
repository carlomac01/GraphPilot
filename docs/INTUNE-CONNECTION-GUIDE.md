# Connecting GraphPilot to your Intune tenant

Use this when you're ready to move from the demo tenant to a real tenant. Nothing here has been run against a real tenant yet. Treat the first connection as a test, and start with read-only use.

## Before you start
- You need permission to create an app registration (Application Administrator or Cloud Application Administrator, or ask someone who has it).
- Someone with Global Administrator or Privileged Role Administrator must grant **admin consent** (all four permissions below require it).
- Your own account needs an Intune role. Read Only Operator is enough to explore; Help Desk Operator or a custom role with *Remote tasks* is needed for sync and rename; *Managed devices: Update* is needed for category changes.

## 1. Create the app registration (about 3 minutes)
1. Microsoft Entra admin center → **App registrations** → **New registration**.
2. Name: `GraphPilot` (any name). Supported account types: **this organisational directory only**.
3. Redirect URI: platform **Public client/native (mobile & desktop)**, value `http://localhost`.
4. After creating it, go to **Authentication** and set **Allow public client flows** to **Yes**. Save.
5. **API permissions** → Add a permission → Microsoft Graph → **Delegated**:
   - `User.Read`
   - `DeviceManagementManagedDevices.Read.All`
   - `DeviceManagementManagedDevices.PrivilegedOperations.All` (sync, rename)
   - `DeviceManagementManagedDevices.ReadWrite.All` (change category)
6. **Grant admin consent** for your organisation.
7. From **Overview**, copy the **Application (client) ID** and **Directory (tenant) ID**.

Do **not** create a client secret or upload a certificate. GraphPilot doesn't use them.

You can reuse the app registration from your existing scripts only if it has delegated permissions and public client flows enabled. A separate registration is cleaner: GraphPilot's permissions stay delegated and limited to what you can do yourself.

## 2. Connect
1. Open GraphPilot → **Connection** → paste both IDs → **Sign in and test**.
2. Sign in in the browser window (MFA and Conditional Access apply as usual).
3. Review the checklist. Expect green for tenant, account, devices and categories. The two action-permission checks show green if admin consent was granted, or a warning if consent will be requested on first use.

## 3. First live run (suggested)
1. Browse devices and compare a few with the Intune admin center.
2. Select **one** test device → **Sync…** → apply. Confirm the check-in time updates in Intune.
3. Rename **one** test device using the **PowerShell** tab with `-WhatIf` first, or **Run in app**.
4. Only then use larger selections.

## Troubleshooting
| Message | Fix |
|---|---|
| Redirect URI mismatch / AADSTS50011 | Add `http://localhost` under *Mobile and desktop applications* |
| "Allow public client flows" / invalid_client | Set *Allow public client flows* to Yes |
| AADSTS65001 consent required | Ask an admin to grant admin consent |
| Intune devices readable: Fail (403) | Assign yourself an Intune role; check consent of `DeviceManagementManagedDevices.Read.All` |
| Rename fails for some Windows devices | Hybrid Microsoft Entra joined devices can't be renamed from Intune |
| Rename of iPads blocked | Only supervised iOS/iPadOS devices can be renamed |

## If you are moving from app-only scripts
Many Intune scripts use app-only certificate authentication with tenant and client IDs and certificate thumbprints written into the script. GraphPilot deliberately doesn't: it signs in as you. If any of your scripts contains a certificate or PFX password in plain text, treat that certificate as exposed, rotate it, and remove the password from the script.
