# ADR-0003: Lightweight Microsoft Graph HTTP client instead of the Graph SDK

- Status: Accepted
- Date: 2026-12-02
- Decision owner: Project owner (delegated to architect)
- Supersedes: None

## Context
Milestone 1 uses seven Graph endpoints: organization, me, managedDevices (list), deviceCategories (list), syncDevice, setDeviceName (beta) and the deviceCategory `$ref` PUT. The Microsoft.Graph and Microsoft.Graph.Beta SDKs are very large generated packages; using beta would need both.

## Options considered
1. **Microsoft.Graph + Microsoft.Graph.Beta SDKs**: typed models and built-in retry, but tens of MB of assemblies, two SDKs and a larger licence/SBOM surface.
2. **Own small client on `HttpClient` + `System.Text.Json`**: about 200 lines, full control of retries, paging and token-host checks, but endpoints must be added by hand.

## Decision
Option 2: `GraphHttpClient` and `GraphIntuneGateway` in GraphPilot.Core.

## Consequences
- Positive: small footprint; explicit security controls (tokens only sent to `https://graph.microsoft.com`, GUID-validated IDs); easy to unit test with a fake handler.
- Negative: new features need hand-written DTOs and endpoints; batching (`$batch`) not yet implemented.
- Licensing: no additional dependencies.

## Revisit conditions
The endpoint count grows beyond what is comfortable to maintain by hand (roughly 25+), or JSON batching and complex models become necessary.
