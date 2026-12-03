# Security Policy

## Supported versions

| Version | Supported |
|---|---|
| 0.1.x (pre-release) | Best effort |

GraphPilot is maintained by one person. Fixes are best effort and there is no guaranteed response time.

## Reporting a vulnerability

Please **do not** open a public issue for a security problem.

Report privately through GitHub's **private vulnerability reporting** (the repository's *Security* tab, then
*Report a vulnerability*). It is turned on when the repository is made public.

Please include the GraphPilot version, Windows version and architecture, steps to reproduce and the impact. Never include tokens, tenant data or personal information in a report.

## Response

The maintainer will acknowledge the report when able, reproduce and assess it, prepare a fix where warranted, and coordinate disclosure. Where appropriate, a GitHub Security Advisory will identify the affected and fixed versions.

## Security design summary

- Delegated sign-in only; GraphPilot stores no client secrets, certificates or passwords.
- Access tokens are sent only to `https://graph.microsoft.com`, and redirects are disabled.
- The token cache is encrypted with Windows DPAPI for the current user.
- Least-privilege Graph scopes, requested incrementally.
- The app runs without administrator rights.
- See `docs/ARCHITECTURE.md` (security boundaries) and `PRIVACY.md`.
