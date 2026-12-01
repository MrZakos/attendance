<!-- Approved by the owner in Claude Code plan mode on 2026-11-30. Copied unchanged except for redacted references to another private repository. -->

# Phase 2 - Persistence and tenant isolation

## Context

Phases 0 and 1 are merged:
- Phase 0: https://github.com/MrZakos/attendance/pull/1
- Phase 1: https://github.com/MrZakos/attendance/pull/2 (commit `cb4af4a`)

You approved starting Phase 2 on 2026-11-30.

Phase 2 is defined in section 7 of the spec (https://claude.ai/artifact/2Bn8VRswC8dcU11gqaxbWB). It covers:
- the EF Core 11 model and migrations;
- the `Tenant` query filter;
- SQL Server row-level security with a session-context interceptor;
- the idempotency store;
- insert-only rules;
- a migration service;
- cross-company tests.

The gate (G1) is that the isolation, DST and failover suites pass, the database ones against real SQL Server in Aspire tests.

It ends as one pull request. Endpoints and sign-in come in Phases 3 and 4.

An independent review of the first draft found nine problems, and all of them are fixed below.

## Design choices, named before code

1. **The app never connects as `sa`:**
   - In local runs and tests, the AppHost generates a secret password (`GenerateParameterDefault`, persisted in user secrets). It builds the API's own connection string from the SQL container's host and port, the login `attendance_api` and that password, with `ConnectRetryCount=0`.
   - Only the migrator connects as `sa`/dbo. It creates or updates that login idempotently: the password is passed as a parameter and quoted with `QUOTENAME`, never logged.
   - The login gets a user in the role `attendance_app`.
   - The publish-mode identities (managed identities) come in Phase 9 under the same user names.
2. **Row-level security, fixed in shape now** (`security.TenantIsolation`):
   - The predicate is `TenantId = SESSION_CONTEXT(N'TenantId') OR USER_NAME() = N'dbo'`. It is fail-closed for every user except dbo, so the migrator and later data migrations still work.
   - Filter predicates, plus block predicates after insert and after update, on every company table.
   - Every company table also has `CHECK (TenantId <> empty GUID)`.
   - Tenants, and in Phase 3 the sign-in tables, are global by design. A coverage test uses an allow-list for them and fails for any other `TenantId` table without both predicates.
   - The SQL lives in a `MigrationBuilder` helper (`AddTenantIsolation`, `DropTenantIsolation`) with a matching rollback.
3. **A known SQL Server issue.** Microsoft documents that SESSION_CONTEXT can give wrong results in parallel plans on reused connections. The migration sets `ALTER DATABASE SCOPED CONFIGURATION SET MAXDOP = 1` (outside a transaction), and a test asserts that setting.
4. **Session context on every connection:**
   - A singleton `DbConnectionInterceptor` reads the company from `eventData.Context`, never from DI, and sets it read-only on each open, synchronous or asynchronous. EF does not reset driver state.
   - SqlClient's silent reconnect is off (`ConnectRetryCount=0`), so every reconnect goes through EF's retry and the interceptor.
5. **Contexts:**
   - `AddPooledDbContextFactory`, plus a scoped factory that sets the context's `TenantId` from `ITenantContext`. This is EF Core's documented pattern.
   - An unset company matches no row.
   - SQL retry on transient errors, and an EF health check on the API's `/health`. Aspire's EF enrichment is not used.
6. **Mapping** (not converter-free, as the first draft claimed):
   - One value-converter convention covers the typed ids, which form composite keys `(TenantId, Id)`.
   - Shifts reference `(TenantId, EmployeeId)` without cascades.
   - `ClockTime` is a complex property, optional for the end time, stored as `datetimeoffset(7)`. That keeps time.now's microseconds, so a stored duration always equals end minus start.
   - Enums get fixed values and `tinyint` columns. `TimeSpan` is stored as `bigint` ticks. Row versions are shadow `rowversion` columns.
   - The named unique index `UX_Shifts_OneOpenPerEmployee` filters on `Status = 0`. The check constraint requires end after start.
   - If EF cannot bind `Shift`'s constructor, it gets a private parameterless one.
7. **Unit of work port.** `IUnitOfWork.CommitAsync` returns committed, unique conflict (with the index name) or concurrency conflict, so Application never touches EF exceptions. The transaction runner for month locks comes with Phase 6, which needs it.
8. **Idempotency store** (Application port, Infrastructure implementation), keyed on `(TenantId, UserId, Key)`:
   - **Claim:** one insert-or-return statement under `UPDLOCK, HOLDLOCK`, so duplicates throw no exceptions. The claim carries a `ClaimToken` generated before the first attempt, so a retried claim recognises itself.
   - **Outcomes:** claimed, replay (stored status and body), in progress, or the key reused with a different request.
   - **Takeover** of a claim older than 30 seconds is a compare-and-swap on the token.
   - **Completion** is a tracked change checked against the token, so a request whose claim was taken over cannot commit twice.
   - `Release` covers the 503 path, and a standalone completion covers the 409 path.
9. **Migrations and the migrator:**
   - `dotnet-ef` 11.0.0 is pinned as a repository-local tool.
   - EF's generated migration files are marked as generated code. Our own code keeps the no-comments rule.
   - `src/Attendance.MigrationService` runs the migrations (EF's migration lock), then the login bootstrap. It exits 0 on success and non-zero on failure.
   - The AppHost makes the API wait for the migrator to finish. The test fixture waits for the migrator first and fails fast unless it exited with 0.

## Files (representative)

**Domain:**
- `Tenants/Tenant.cs`, `Shifts/ClockEvent.cs`, `Audit/AuditEvent.cs`
- Fixed enum values in `ShiftStatus`, `EmployeeStatus` and `ClockTimeSource`

**Application:**
- `Tenancy/ITenantContext.cs`
- `Identity/IIdGenerator.cs`
- `Persistence/IUnitOfWork.cs`, plus its outcomes
- `Idempotency/IIdempotencyStore.cs`, plus its outcomes

**Infrastructure:**
- `Persistence/AttendanceDbContext.cs`
- `Persistence/Configurations/*.cs`
- `Persistence/TenantSessionContextInterceptor.cs`
- `Persistence/ScopedAttendanceDbContextFactory.cs`
- `Persistence/EfUnitOfWork.cs`
- `Persistence/TenantIsolationMigrations.cs`
- `Persistence/DesignTimeDbContextFactory.cs`
- `Persistence/PersistenceRegistration.cs`
- `Persistence/Migrations/*`
- `Idempotency/SqlIdempotencyStore.cs`
- `Identity/SqlServerSequentialIdGenerator.cs`

**New project:** `src/Attendance.MigrationService` (`Program.cs`, `DatabaseMigrator.cs`, `ApiLoginBootstrapper.cs`).

**Other changes:**
- AppHost: a SQL container locally and Azure SQL when publishing; the generated password; the API connection string; the migrator first.
- API: `AddPersistence` and its health check.
- `.config/dotnet-tools.json`, `.editorconfig`, `CLAUDE.md`, `Directory.Packages.props` (EF Core SqlServer and Design 11.0.0, the EF health-check package 11.0.0), `Attendance.slnx`.

## Tests

**`tests/Attendance.EndToEnd.Tests`** (Aspire, real SQL Server):
- The AppHost starts once per test assembly through xUnit v3's assembly fixture. The fixture waits for the migrator to exit with 0 before anything else.
- Tests connect as `attendance_api`; only admin checks use `sa`. Each test creates its own new companies.

Test cases:
- **Isolation:**
  - The EF filter shows company A only A's rows.
  - Raw SQL under A sees only A, and nothing when no company is set.
  - An insert or update moving a row to B is blocked.
  - A shift pointing at B's employee is refused.
  - An empty company id is refused.
- **Coverage:** every `TenantId` table outside the allow-list has both predicates, and `MAXDOP` is 1.
- **Pooling:** with a dedicated pool (its own application name, maximum size 1), the same server session id serves company A and then B, each seeing only its own rows. Covered for both synchronous and asynchronous opens.
- **Reconnect:** a killed session, whether on an open connection or a pooled one, reconnects through EF's retry and still returns only that company's rows.
- **Insert-only:** as `attendance_api`, inserting a clock event or audit event works, and updating or deleting one is denied.
- **Shift rules in SQL:** a second open shift for the same employee is refused, and the unit of work names `UX_Shifts_OneOpenPerEmployee`. A flagged or closed shift plus a new open one is allowed. End before start is refused.
- **Round trip:** every entity is saved and read back. 02:30+02:00 and 02:30+01:00 on 2026-10-25 keep their offsets and microseconds, and sort by instant.
- **Idempotency:**
  - claim, then in progress, then complete, then replay;
  - a different request under the same key is refused;
  - 10 parallel claims give exactly one "claimed";
  - a retried claim with the same token recognises itself;
  - a stale claim is taken over, and the old holder's completion then fails;
  - release frees the key.
- **Id order:** generated ids sort in SQL Server in the order they were made.
- **The existing health test** now also covers the database.

**`tests/Attendance.Infrastructure.Tests`:** the id generator's order through `SqlGuid` (no database), and that a scoped context carries the current company.

**`tests/Attendance.Architecture.Tests`:** Application still references no EF Core.

## Steps

1. Branch `phase-2-persistence`; add the local tool manifest and the packages.
2. Domain changes, Application ports, then the EF model, configurations, interceptor and unit of work.
3. Initial migration plus the isolation helper, the role grants and the `MAXDOP` setting.
4. Migrator and login bootstrap; AppHost wiring; API registration.
5. Idempotency store and id generator.
6. Tests in the order above. Full Release build with 0 warnings; all tests.
7. Spec update:
   - section 4: `datetimeoffset(7)`, the built table list, and the global tables;
   - section 5: the predicate shape, `MAXDOP`, and the API login;
   - section 9: the Phase 2 findings.
8. Commit, push, open pull request #3, merge when CI is green, report.

## Verification

- `dotnet build -c Release --no-incremental`: 0 warnings, 0 errors.
- `dotnet test --solution Attendance.slnx -c Release`: every suite passes, with the end-to-end suite running once against a SQL Server started by Aspire.
- `aspire run`: the migrator finishes with exit code 0, the API connects as `attendance_api`, and `/health` reports the database healthy.
- CI is green on the pull request.

## Not in Phase 2

- Endpoints, sign-in and handlers come in Phases 3 and 4; the worker's database login comes in Phase 5; the month-lock transaction runner in Phase 6.
- Production managed identities come in Phase 9.
- The idempotency cleanup job (Phase 5) and the retention purge (Phase 6).
