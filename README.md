# Attendance

Multi-tenant employee attendance system. Employees clock in and out; every clock time comes from an external Europe/Zurich time source and is stored with its UTC offset. Each company's data is isolated from every other company's.

- Specification, the source of truth: [Employee Attendance System - Specification and Implementation Plan](https://claude.ai/artifact/2Bn8VRswC8dcU11gqaxbWB)
- One-page summary: [Attendance System Summary](https://claude.ai/artifact/CeLc34fqBNeBV499VAE8mo)

## Prerequisites

- .NET SDK 11.0.100, pinned in `global.json`.
- Aspire CLI 17.0.0: `dotnet tool install -g Aspire.Cli --version 17.0.0`. The AppHost build takes the Aspire dashboard and DCP from it.
- Docker, running: Aspire starts SQL Server and Redis as containers.
- From Phase 7, for the React app: Node 24 (`nvm use 24.14.0`).

## Run

```
aspire run
```

The Aspire dashboard shows `sql`, `redis`, `api` and `worker`. The API's health endpoint is `/health`.

## Test

```
dotnet test -c Release
```

- `tests/Attendance.Domain.Tests`: shift rules, the missing clock-out limit, DST cases for 2026 and 2027, manual times in the skipped and repeated hours, month lengths.
- `tests/Attendance.Application.Tests`: `TrustedClock`: validation, failover, provider health, server-clock skew, metrics.
- `tests/Attendance.Infrastructure.Tests`: the time.now and time.foo adapters against recorded bodies, timeouts, cancellation and the no-retry registration. Their live contract tests run only with `ATTENDANCE_LIVE_TESTS=1`.
- `tests/Attendance.Architecture.Tests`: the layer rules (Domain, then Application, then Infrastructure; no layer depends on a host).
- `tests/Attendance.EndToEnd.Tests`: starts the whole AppHost through Aspire.Hosting.Testing, with real SQL Server and Redis containers. Needs Docker.

## Layout

| Path | Holds |
| --- | --- |
| `src/Attendance.AppHost` | Aspire orchestration: SQL Server, Redis, API, worker |
| `src/Attendance.ServiceDefaults` | OpenTelemetry, health checks, service discovery, HTTP resilience |
| `src/Attendance.Domain`, `Application`, `Infrastructure` | The layers, filled from Phase 1 |
| `src/Attendance.Api` | Minimal API host, versioned under `/api/v1` |
| `src/Attendance.Worker` | Scheduled jobs |
| `tests/` | Architecture and end-to-end tests |
| `docs/threat-model.md` | STRIDE threat model |

## Status

Phase 1, domain rules and trusted time. The phases and their gates are in section 7 of the specification.
