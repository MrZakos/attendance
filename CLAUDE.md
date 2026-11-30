# CLAUDE.md -- Attendance

Multi-tenant employee attendance system for Swiss companies; the first customer is in Zurich.

## Source of truth

- Specification: https://claude.ai/artifact/2Bn8VRswC8dcU11gqaxbWB. It is a Claude Doc: read it through the Claude Docs connector before changing behaviour, because the owner may have edited it.
- Summary page: https://claude.ai/artifact/CeLc34fqBNeBV499VAE8mo.
- Decisions D1-D12 and the decision log are in section 9 of the specification.

## Rules

- Plan first. One phase per pull request (specification section 7); merge after CI is green.
- No comments in code; names carry the intent.
- Clock-in and clock-out times come only from the external time sources (section 3), never from the browser or the server clock.
- Correctness lives in SQL Server: constraints, row versions, row-level security. Redis holds only scheduled-job locks and is never on the clocking path.
- Secrets live only in user secrets locally and in deployment secrets in production: never in the repository, the specification, logs or commits. The production Redis connection string is one of them.
- Package versions live in `Directory.Packages.props`. Check a version on NuGet before adding it. No packages with commercial licences (MediatR 13 and later, FluentAssertions 8 and later).
- Verify before claiming: `dotnet build -c Release` with 0 warnings, then `dotnet test -c Release`.

## Known constraints

- Aspire 17: the AppHost build needs the Aspire CLI at the same version as `Aspire.Hosting.AppHost`. CI installs it with `.github/actions/install-aspire-cli`.
- Asp.Versioning.OpenApi 10.2.3 needs Microsoft.OpenApi 2.x, while Microsoft.AspNetCore.OpenApi 11 needs 3.11 or later. The API therefore uses Asp.Versioning.Mvc.ApiExplorer with the built-in OpenAPI document, and the analyzer rules AV0029 and AV0030 are off for the API until a compatible Asp.Versioning.OpenApi ships.
- The provided production Redis (Redis Cloud, Azure East US) does not accept TLS on its port (checked 2026-11-30).
- Local launch profiles use http, so the end-to-end tests and CI need no developer certificate.
- Microsoft.Data.SqlClient refuses invariant globalization (`NotSupportedException`), so globalization stays on in every project; container images need ICU.
- On .NET 11 the logging abstractions come with the platform: an explicit `Microsoft.Extensions.Logging.Abstractions` reference fails the build (NU1510).
- `RemoveAllResilienceHandlers` is experimental (EXTEXP0001); the warning is off for `TimeSourceRegistration.cs` only, because the time-source clients must not carry the default resilience handler's retries.

## Time sources

- Order: time.now, then time.foo (owner choice 2026-11-30, replacing Azure Maps). Both are free and need no key; time.foo allows 120 requests a minute per IP.
- `TrustedClock` (Application) accepts a reading only if the zone, the IANA offset, local against UTC, no cache and the 2-minute server check all hold; two providers that agree outvote a drifting server clock.
- Provider health replaces circuit breakers: 3 failures in a row rest a provider for 30 s, a 429 rests it for its Retry-After, and resting providers are still asked last.
- Live contract tests run with `ATTENDANCE_LIVE_TESTS=1` (`.github/workflows/live-time-sources.yml`, nightly); the time.now attribution link belongs on the app's About screen.

## Layout

- `src/Attendance.AppHost`: Aspire orchestration.
- `src/Attendance.ServiceDefaults`: telemetry, health, resilience.
- `src/Attendance.Domain`, `src/Attendance.Application`, `src/Attendance.Infrastructure`: the layers.
- `src/Attendance.Api`: Minimal API host.
- `src/Attendance.Worker`: scheduled jobs.
- `tests/`: architecture and end-to-end tests.
- `docs/threat-model.md`: STRIDE threat model.
