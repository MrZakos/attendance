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

The Aspire dashboard shows `sql`, `redis`, `migrations`, `api`, `gateway`, `worker`, `prometheus` and `grafana`. `migrations` applies the schema and prepares the API's own database login, then finishes; the API starts after it, and the gateway after the API. Browsers and clients use the gateway, http://localhost:5080; the API itself is internal. The API's health endpoint is `/health` and includes the database.

The first operator is created by `migrations`.
1. Its activation code is the secret parameter `operator-activation-code` on the dashboard.
2. Activate `operator@platform` with `POST /auth/activate`.
3. Sign in with `POST /auth/sign-in`, then enrol an authenticator app through `/auth/mfa/authenticator`, or a passkey through `/auth/passkeys`.

The company admin adds employees with `POST /api/v1/employees`. Each employee gets a one-time activation code to hand over. Teams come from `POST /api/v1/teams`; an employee joins one through `teamId` when added, and `PUT /api/v1/teams/{id}/managers`, with the team's `version` in `If-Match`, names a team's managers, who must then enrol a second factor. `GET /api/v1/employees` lists employees page by page, `PUT /api/v1/employees/{id}` changes a name or team, and `POST /api/v1/employees/{id}/deactivate` ends a person's access at once (`/reactivate` restores it).

An activated employee clocks with `POST /api/v1/me/clock-in` and `POST /api/v1/me/clock-out`. Each call sends a new UUID in the `Idempotency-Key` header, and a retry sends the same one. `GET /api/v1/me/status` and `GET /api/v1/me/timesheet?from=2026-12-01&to=2026-12-31` read the results back. Every time comes from time.now, or from time.foo when time.now fails.

Prometheus and Grafana start with the app. Open Grafana from its link on the dashboard to see the "Attendance core metrics" dashboard: requests, response times, rate-limit refusals, clock actions by outcome and time-source health.

Every POST needs the token from `GET /auth/antiforgery` in the `X-XSRF-TOKEN` header. The Scalar page at `/scalar` lists the endpoints, and the published contract is `docs/openapi/v1.json`.

## Test

```
dotnet test -c Release
```

- `tests/Attendance.Domain.Tests`:
  - shift rules and the missing clock-out limit;
  - DST cases for 2026 and 2027, with manual times in the skipped and repeated hours;
  - month lengths;
  - sign-in names and company codes;
  - team names.
- `tests/Attendance.Application.Tests`:
  - `TrustedClock`: validation, failover, provider health, server-clock skew, metrics;
  - the platform, company-settings, employee, team and clocking handlers, with fakes: stored and released answers, refusals before the key is claimed, flagging and timesheet totals, and the Manager role following the team links.
- `tests/Attendance.Infrastructure.Tests`:
  - the time.now and time.foo adapters against recorded bodies, timeouts, cancellation and the no-retry registration;
  - the SQL Server id order and the company carried by a pooled context;
  - TOTP against the RFC 6238 vectors, activation-code and recovery-code formats, and the password rules.
  - The live contract tests run only with `ATTENDANCE_LIVE_TESTS=1`.
- `tests/Attendance.Api.Tests`: the production cookie settings, the MFA rules, problem codes, the JSON context, the Idempotency-Key header and the forwarded headers from the gateway.
- `tests/Attendance.Gateway.Tests`: the gateway on a real Kestrel against a stub API: the per-address allowance, requests in flight, body size, its own health, and the client address it forwards; plus the address grouping shared with the API.
- `tests/Attendance.Architecture.Tests`: the layer rules (Domain, then Application, then Infrastructure; no layer depends on a host).
- `tests/Attendance.EndToEnd.Tests` needs Docker. It starts the whole AppHost once through Aspire.Hosting.Testing, with real SQL Server and Redis containers, and checks:
  - company isolation: the query filter and row-level security;
  - pooled and killed connections, insert-only evidence, shift constraints, DST round trips and the idempotency store;
  - activation, sign-in, lockout, authenticator and recovery codes, sessions and sign-out, antiforgery, roles, operator actions and company settings, through a browser-like client;
  - passkeys, through a software authenticator: P-256, `none` attestation, CBOR;
  - adding, listing, editing, deactivating and reactivating employees; teams and managers: a new manager having to enrol a second factor, a manager of two teams keeping the role, a stray role removed at the next change; another company's ids answering 404 for every id in the contract; and the OpenAPI document against `docs/openapi/v1.json`;
  - clocking against fake time providers: client times ignored, retries and parallel keys, a slow or wrong provider, both providers down, the 2026 and 2027 clock changes, status and timesheets, the missing clock-out limit, the per-user limit, and clocking with Redis stopped.

## Layout

| Path | Holds |
| --- | --- |
| `src/Attendance.AppHost` | Aspire orchestration: SQL Server, Redis, API, worker |
| `src/Attendance.ServiceDefaults` | OpenTelemetry, health checks, service discovery, HTTP resilience |
| `src/Attendance.Domain`, `Application`, `Infrastructure` | The layers, filled from Phase 1 |
| `src/Attendance.Api` | Minimal API host: `/auth` for sign-in, versioned business endpoints under `/api/v1`; internal |
| `src/Attendance.Gateway` | YARP gateway: the only published endpoint, rate limits per client address and in flight |
| `src/Attendance.Worker` | Scheduled jobs |
| `src/Attendance.MigrationService` | Applies EF Core migrations and prepares the API login, then exits |
| `tests/` | Unit, architecture and end-to-end tests |
| `docs/threat-model.md` | STRIDE threat model |

## Status

Phase 4: adding employees and the clocking API (clock-in, clock-out, status, timesheet). Phase 5, management, is next. The phases and their gates are in section 7 of the specification.
