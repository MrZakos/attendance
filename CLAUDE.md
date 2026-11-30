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
- In Aspire 17, `EndpointProperty.Host` of the SQL Server container resolves to `host.docker.internal` when a project reads it, and the proxy does not listen there. The API's connection string uses `EndpointProperty.IPV4Host`, as Aspire's own SQL connection string does.
- EF Core 11 names migration classes with their timestamp (`_20261130210213_InitialSchema`). Do not pass `--namespace` to `dotnet ef migrations add`: it moves the model snapshot into a stray folder.
- The SQL Server container is 2022 (`2022-latest`), so the model pins compatibility level 160 (`AttendanceSqlServer`) and never uses the SQL Server 2025 `json` type.
- On Linux, SqlClient reports a connection the server closed as error 0 with severity 20, which EF Core's transient list leaves out (Windows reports 10054). `AttendanceExecutionStrategy` therefore also retries severity 20 and above.

## Database

- The API connects as `attendance_api`, a member of the role `attendance_app`, never as `sa`. Only `src/Attendance.MigrationService` connects as the owner: it applies the migrations, then creates or updates that login. Locally the password is the generated AppHost parameter `sql-api-password`; Aspire 17 persists it in `%USERPROFILE%\.aspire\secrets\<UserSecretsId>\Development.json`, not in `dotnet user-secrets`.
- Row-level security: the policy `security.TenantIsolation` filters and blocks (after insert, after update) every company table by `SESSION_CONTEXT(N'TenantId')`, and filters `Tenants` by its `Id`; only `dbo` is exempt. `TenantSessionContextInterceptor` sets the value, read-only, on every connection open. `AttendanceSqlServer` forces `ConnectRetryCount=0`, so SqlClient never reconnects behind the interceptor's back.
- A request without a company gets no context (it throws). Jobs use `TenantDbContextFactory.CreateFor(company)`; only the health check uses the empty company.
- Idempotency: a request that writes completes its claim with `StageCompletion`, so the completion commits in the same transaction as the writes; `CompleteWithoutChangesAsync` is only for outcomes that wrote nothing. A takeover happens inside one SQL statement and only for a stale claim of the same request or an expired key.
- A new company table needs: `TenantId` first in its key, `RequireTenant()`, grants through `GrantToAppRole`, and the policy's three predicates (extend it with `ALTER SECURITY POLICY` in the same migration). `DatabaseSecurityTests` fails otherwise; global tables are listed there.
- `ClockEvents` and `AuditEvents` are insert-only for the API. `MAXDOP` is 1, because SESSION_CONTEXT can give wrong results in parallel plans.
- Contexts come only from `TenantDbContextFactory` (pooled) or the scoped registration that uses it; never register `IDbContextFactory<AttendanceDbContext>`, because a pooled context would keep the previous company.
- New migration: `dotnet tool run dotnet-ef migrations add <Name> --project src/Attendance.Infrastructure --startup-project src/Attendance.MigrationService --output-dir Persistence/Migrations`. Migrations are generated code; put hand-written SQL in helpers such as `SecurityMigrations`. A statement that cannot run in a transaction gets a migration of its own.
- For Phase 9: Azure Container Apps does not honour `WaitForCompletion`, so migrations run as a job there; the predicate exempts the migrator only if its identity maps to `dbo`.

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
- `src/Attendance.MigrationService`: applies migrations and prepares the API login, then exits; the API waits for it.
- `tests/`: unit, architecture and end-to-end tests; the end-to-end suite starts the AppHost once and runs against real SQL Server.
- `docs/threat-model.md`: STRIDE threat model.
