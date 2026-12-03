# Roadmap

Short prioritised view, not a promise of delivery dates.

## Now: Milestone 1 (implemented locally, demo-verified)
- Connection + diagnostics, demo tenant, device explorer, bulk Sync / Rename / Set category, three execution routes.

## Next: Milestone 2, first live connection
- Live bulk actions against a real test tenant (see `docs/INTUNE-CONNECTION-GUIDE.md`); fix whatever it reveals.
- "Saved queries" (for example "Sales laptops on Windows 11 24H2") to replace per-script filters.
- Device details: hardware information on demand (Wi-Fi IPv4) and an **out-of-network check** (allowed IP prefixes).
- Export device details for a pasted list of UPNs.

## Later / exploratory
- Remove primary user (destructive: needs an extra confirmation design).
- Entra device `extensionAttribute` tagging by group.
- Reports: users with SMS/voice MFA only; account sign-in investigation; inactive Teams.
- OneDrive: create a folder for every member of a group.
- Optional app-only certificate mode (threat model first).
- Graph `$batch` for faster bulk runs; MSIX packaging and code signing; original app icon.

## Deferred or rejected
- Creating certificates/PFX files inside the app: rejected, because the app uses delegated auth and must not generate or store private keys.
