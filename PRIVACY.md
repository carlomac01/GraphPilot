# Privacy Notice — GraphPilot

_Last updated: 2026-12-08 (version 1.0.0). The installers make no network connections._

GraphPilot is a desktop application that runs on your PC. The project operates **no servers, accounts, analytics, telemetry or crash reporting**. The project maintainer receives no data from your use of GraphPilot.

## What GraphPilot connects to
| Destination | When | What is sent | Why |
|---|---|---|---|
| Microsoft Entra ID (`login.microsoftonline.com`), via your web browser | When you sign in or consent to a permission | Your sign-in, handled entirely by Microsoft; GraphPilot never sees your password | To get an access token for your tenant |
| Microsoft Graph (`graph.microsoft.com`) | After sign-in, when you load data or run an action you confirmed | Requests for your profile, tenant name, managed devices and device categories; the sync, rename and category changes you confirmed, including creating, renaming or deleting device categories | To read and change Intune device data on your behalf |

The demo tenant makes **no network connections**. GraphPilot doesn't check for updates. The only web pages it opens are Microsoft admin and documentation pages, in your browser, when you click a button.

Microsoft processes these requests under your organisation's agreement with Microsoft. Its privacy statement applies to that processing.

## What is stored on your PC
All in `%LOCALAPPDATA%\GraphPilot`, for your Windows user only:

| Item | Contents | Retention |
|---|---|---|
| `settings.json` | The directory (tenant) ID and application (client) ID you entered (identifiers, not secrets), plus your Settings choices (theme, requests at the same time, default action route) | Until you choose Forget in Settings or delete it |
| `auth\msal_token_cache.bin` | Sign-in tokens, encrypted with Windows DPAPI for your user account | Until you choose Disconnect (removes the cached tokens) or delete it |
| `logs\graphpilot-YYYYMMDD.log` | What GraphPilot did: actions, counts, Intune device IDs and names, error codes. Never tokens; e-mail-like values are redacted | Deleted automatically after 14 days |

Device data (names, serials, users, models) is held **in memory** while the app runs. It is written to disk only if you export a CSV file or save a PowerShell script, to a location you choose. Those files can contain personal information about your organisation's users, so store and share them accordingly.

## Your controls
- Use **Disconnect** on the Connection page to sign out, or **Settings > Privacy and stored data > Sign out and delete** to also delete the token cache from earlier sessions.
- Use **Settings > Connection > Forget** to remove the saved tenant and client IDs.
- Delete `%LOCALAPPDATA%\GraphPilot` to remove all GraphPilot data from the PC.
- Your organisation controls what GraphPilot can access, through the app registration's permissions and your Intune role.

## Responsibility
When you use GraphPilot against your organisation's tenant, your organisation remains responsible for the personal information in that tenant, including under the Privacy Act 1988 (Cth) and the Australian Privacy Principles where they apply. GraphPilot is a tool, and its maintainer doesn't collect, hold or process that information.

## Changes
Material changes to network behaviour or stored data will be recorded in this file and in `CHANGELOG.md` before release.
