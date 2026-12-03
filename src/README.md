# Source projects

| Project | What it holds |
|---|---|
| `GraphPilot.Core` | Microsoft Graph client, sign-in, the demo tenant, device queries, action planning and execution, PowerShell, admin-center and CSV output. No UI. |
| `GraphPilot.Presentation` | View models, UI service interfaces, the session and the activity log. No UI framework references, so it is unit-tested. |
| `GraphPilot.App` | The WinUI 3 app: window, pages, window services, Markdown viewer and composition root. |

See [docs/ARCHITECTURE.md](../docs/ARCHITECTURE.md).