<!-- Approved by the owner in Claude Code plan mode on 2026-12-01. Copied unchanged except for redacted references to another private repository. -->

# Phase 5: Management, plus a YARP gateway and local Prometheus and Grafana

## Context

Phase 4 is merged (PRs #6 and #7, 2026-12-01): employees clock in and out through the API. You chose on 2026-12-01 to plan Phase 5 next, and asked for two additions: a YARP gateway with rate limits, and Prometheus and Grafana with a few core metrics.

Phase 5 (spec section 7) is done when FR-02 to FR-04, FR-12 to FR-15, FR-18 and FR-22 pass:

| FR | What |
| --- | --- |
| FR-02 | Admins add employees one by one or by CSV import (personnel number, name, sign-in name, team); each new account gets a one-time activation code |
| FR-03 | Admins deactivate employees: no sign-in, no clocking, records stay; their open shifts are flagged for review |
| FR-04 | Admins manage teams and assign managers; a manager may manage several teams |
| FR-12 | The sweep flags shifts open longer than the company limit; it never sets an end time and flags a shift once |
| FR-13 | Managers and admins add, edit or void shifts with a mandatory reason; originals are kept and visible to the employee |
| FR-14 | A manual time in the repeated autumn hour must state CET or CEST; one in the skipped spring hour is rejected |
| FR-15 | Managers see who is clocked in now and team timesheets with flags (missing clock-out, manual, corrected) |
| FR-18 | Clock events, corrections, setting changes and sign-ins go to an append-only audit log, which admins read |
| FR-22 | A forgotten password is reset by an admin issuing a new activation code |

Also in this phase: the hourly idempotency cleanup, both jobs under Redis locks (spec test case 6: with Redis stopped, the next run is skipped), and the spec's "an admin resets a lost authenticator" (section 5).

## Your decisions (2026-12-01)

1. A manager may fix their own shifts, like anyone else's; the audit log shows it.
2. A CSV import with an unknown team name is rejected whole, listing the unknown names.
3. An admin can reactivate a deactivated employee.
4. Issuing a new activation code (password reset) ends all of that person's sessions at once.
5. Prometheus and Grafana run locally with `aspire run`; production monitoring is decided in Phase 9 (the spec plans Azure Monitor).

## Delivery: five PRs, each reviewed by an independent agent and merged when CI is green

| PR | Content | Why this order |
| --- | --- | --- |
| 5a | YARP gateway with rate limits | Changes the front door and the client address the API sees; every later end-to-end test then runs through it |
| 5b | Prometheus and Grafana, core metrics | Later PRs add their metrics to one place |
| 5c | Employees, teams and managers (FR-02, 03, 04, 22, reactivation, authenticator reset, the 404 guard) | Corrections and manager views need teams and the Manager policy |
| 5d | Manual shifts, corrections and manager views (FR-13, 14, 15) | Needs 5c |
| 5e | Worker jobs, worker login, Redis locks, audit query (FR-12, cleanup, FR-18) | Changes the worker and the test fixture together |

The Phase 5 gate is met after 5e. Met in CI on 2026-12-02: 699 tests, 179 of them end to end. The local walkthrough follows when the machine has memory free (owner, 2026-12-02: the docs come first).

## 5a: YARP gateway

- New host `src/Attendance.Gateway`: ASP.NET Core with `Yarp.ReverseProxy` and `Microsoft.Extensions.ServiceDiscovery.Yarp` (versions checked on NuGet first), service defaults and health. A project, not the Aspire YARP container, because rate limiter policies need code.
- **Routes:** everything goes to the `api` cluster through service discovery, except `/health` and `/alive`, which the gateway does not forward.
- **AppHost:** the gateway gets the external endpoint; the API loses `WithExternalHttpEndpoints` and becomes internal.
- **Rate limits at the gateway** (section `Gateway:RateLimits`, all configurable, tuned by the Phase 8 load test):
  - per client address (IPv4, or IPv6 /64): a token bucket of 600 that refills 10 a second, sized for an office behind one address at shift change;
  - a global concurrency limit of 1,000 requests in flight;
  - request bodies capped at 1 MB (the CSV import route gets its own cap in 5c).
- **What stays in the API:** the per-user and per-company clock limits and the sign-in limit. The gateway cannot see who is signed in, because the cookie holds only a session key.
- **Forwarded headers:** YARP sends `X-Forwarded-For`, `-Proto` and `-Host`. The API turns on `UseForwardedHeaders`, trusting only the gateway (loopback locally; Phase 9 sets the Container Apps network). Without this, every client would share the gateway's address in the sign-in limit and in the audit.
- **One 429 shape:** every 429, from the gateway or the API, is the same Problem Details (`rate-limited`, `Retry-After`). `ClientAddress` and the 429 writer move to `Attendance.ServiceDefaults`, so both hosts share them.
- **Tests:**
  - New `tests/Attendance.Gateway.Tests` (WebApplicationFactory, a stub destination, low limits): per-address 429 with `Retry-After`, the concurrency limit, 413 for large bodies, `/health` not forwarded, forwarded headers set.
  - End to end: `BrowserClient` now goes through the gateway (the fixture raises the gateway limit); a full sign-in and clock-in pass through it, and the API's sign-in limit keys on the client address.
- Phase 7 will serve the React app from the same gateway, so the app and the API share one origin, as SameSite=Strict cookies need.

## 5b: Prometheus and Grafana (local)

- **AppHost, run mode only:**
  - a `prometheus` container (pinned version) with its OTLP receiver turned on;
  - a `grafana` container (pinned version) with a provisioned Prometheus data source and one dashboard, from files under `src/Attendance.AppHost/observability/`;
  - Grafana's admin password is a generated, persisted secret parameter, and anonymous viewing is on locally.
- **Metrics are pushed, not scraped:**
  - Service defaults add a second OTLP metrics exporter that posts to Prometheus when its address is configured. The AppHost sets it for the API, the gateway and the worker.
  - This needs no prerelease Prometheus exporter package, and it reaches the worker, which has no HTTP endpoint to scrape.
  - The Aspire dashboard keeps receiving everything.
- **Core metrics on the dashboard:**
  - requests by service and status class;
  - p95 latency by route;
  - 429s at the gateway and at the API;
  - clock actions per minute by action and outcome: a new `Attendance.Clocking` meter;
  - time sources by provider and outcome, with p95 round trip and skew (existing meter);
  - missing clock-outs flagged and job runs by outcome (panels added in 5e).
- **Tests:** an end-to-end test clocks in, then queries Prometheus's HTTP API until the clock-action counter appears. The fixture leaves Grafana out; the walkthrough checks it.

## 5c: Employees, teams and managers

- **Tables** (attendance context, row-level security through a new `ALTER SECURITY POLICY` helper, the named Tenant query filter, grants pinned by `DatabaseSecurityTests`):
  - `Teams` (name unique per company, RowVersion);
  - `TeamManagers` (TeamId, EmployeeId);
  - `Employees.TeamId` (nullable; foreign key to `Teams`).
- **Managers:**
  - A new `Policies.Manager` (full session, company, Manager or CompanyAdmin role), so MFA is always enforced. Handlers then scope every read and write to the caller's teams through `TeamManagers`; admins see all teams.
  - `PUT /teams/{id}/managers` replaces the team's managers under the company accounts lock. It writes the links, then recomputes the Manager role from the links inside the lock. A mismatch left by a crash is safe either way: a role without links sees nothing, and links without the role are refused by the policy.
  - Consequence to know: a promoted employee must enrol a second factor, and until then cannot clock. The next claims refresh (within a minute) turns the requirement on. They sign in again and enrol.
- **Employees:**
  - `GET /employees` (keyset paging, filter by team and status; names loaded from the accounts in one batch);
  - `GET` and `PATCH /employees/{id}` (display name and team): the ETag combines the employee row version and the account's concurrency stamp, and a PATCH that changes nothing still checks If-Match;
  - `POST /employees` gains an optional team.
- **Deactivate** (`POST /employees/{id}/deactivate`):
  1. the account is made inactive and its sessions are deleted;
  2. the employee row is deactivated;
  3. an open shift is flagged for review, ignoring the limit;
  4. their manager links and the Manager role are removed;
  5. the change is audited.
- **Reactivate** (`POST /employees/{id}/reactivate`): the account and the employee row are active again; manager links are not restored.
- **Password reset** (`POST /employees/{id}/activation-code`), for pending or activated accounts:
  - revokes old codes, issues a new one and clears a lockout;
  - ends all sessions at once (your decision 4);
  - answers `no-store`, audited without the code.
- **Authenticator reset** (`POST /employees/{id}/second-factor/reset`): clears the TOTP key, recovery codes and passkeys, ends sessions, and is audited. The person then signs in and enrols again.
- **CSV import** (`POST /employees/import`, `text/csv`, at most 500 rows and 1 MB):
  - Columns: personnel number, display name, sign-in name (before the @), team. Both `,` and `;` separators are accepted, UTF-8 with or without BOM.
  - Every row is validated first: format, duplicates inside the file, numbers or names taken by someone else, unknown teams (your decision 2). Any error gives 400 with every row's errors, and nothing is saved.
  - Then each row goes through the add-employee flow. The answer holds a result per row, with codes, `no-store`.
  - A row already added and still pending is left alone, without a new code, so codes already handed out stay valid. A lost code is reissued per employee.
- **The 404 rule, enforced by a guard test:**
  - Another company's id answers 404 whether it sits in the path, the query or the body, including employee and team ids in bodies and filters.
  - A guard test reads `docs/openapi/v1.json` and fails if any uuid parameter or body property is missing from the cross-company test table. `/platform/tenants/{id}` is the one listed exemption.

## 5d: Manual shifts, corrections and manager views

- **Table `ShiftCorrections`:** Kind (Added, Corrected, Voided), Before and After JSON, Reason, ActorUserId, CreatedAtUtc. It is insert-only for the app role, like `ClockEvents`.
- **Domain:**
  - `Shift.AddManual`, `Correct(start?, end?)` (recomputes the work date and duration) and `Void()`.
  - Manual times go through the existing `ManualTimeResolver`, giving 400 `time-skipped`, `offset-required` (both offsets listed) and `offset-invalid`.
  - Manual times later than now are refused.
- **Endpoints:**
  - `POST /attendance/shifts`, `PATCH /attendance/shifts/{id}` (If-Match) and `POST /attendance/shifts/{id}/void` all need a reason and an `Idempotency-Key`. The request hash covers the route and the body, so the same key with another body gets 422.
  - Each write runs in one transaction:
    1. an application lock on the employee;
    2. the overlap check (409 `shift-overlaps` against any other shift that is not voided);
    3. the change, the correction row and the audit event, with the stored answer.
  - Lock order fixed for Phase 6: the month row first, then the employee. Superseded: the Phase 6 month lock is a dummy endpoint (owner decision 2026-12-02).
- **Who:**
  - managers for their teams and for themselves (your decision 1), admins for everyone;
  - the employee sees every change to their own shifts through `GET /attendance/shifts/{id}/history`, which lists the original punches and every correction.
- **Views:**
  - `GET /attendance/presence`: who is clocked in now, in scope.
  - `GET /attendance/shifts?employeeId&teamId&from&to&flag&after&limit`: keyset paging, flags `missing-clock-out`, `manual`, `corrected`, `voided`.
  - Shift answers gain `manual` and `corrected`. The employee's timesheet now lists voided shifts, without counting them, so the history stays reachable.

- **As built (5d-1):** the pull request splits 5d into 5d-1 (corrections and history) and 5d-2 (presence and team shifts). Changes against this plan:
  - the version is `Shift.Revision`, raised by every change, because a correction's answer is stored before the commit;
  - manual and corrected shifts are shorter than 24 hours;
  - "later than now" uses the server clock plus the 2-minute tolerance, so the accepted 2027 clock-change cases are unit-tested until 2027 has passed;
  - a void needs `If-Match` too, so a stale copy cannot discard a colleague's correction;
  - a manager outside their reach gets 404, and changing their own shifts needs a current team link;
  - a flagged shift counts only at its start in the overlap check.
- **As built (5d-2):** as planned. The marks are named `missing-clock-out`, `manual`, `corrected` and `voided`; presence lists open shifts only; the team filter follows today's membership; a page holds at most 100 shifts over at most 31 days.

## 5e: Worker jobs, worker login, Redis locks, audit query

- **Listing companies under row-level security:**
  - A parameterless procedure `security.CompaniesForJobs` with `EXECUTE AS OWNER` returns company ids only; the `security` schema is explicitly owned by `dbo`.
  - Tests:
    - the worker login gets every company through the procedure, and none through a direct SELECT;
    - no other module runs as another principal.
- **Worker login:**
  - Login `attendance_worker` in role `attendance_jobs`, with:
    - SELECT on Tenants and Employees;
    - SELECT on Shifts and UPDATE on `Shifts([Status], [Revision])` only, so SQL enforces "never sets an end time" (a flag raises the revision since 5d-1);
    - INSERT on AuditEvents;
    - SELECT and DELETE on IdempotencyKeys;
    - EXECUTE on the procedure.
  - AppHost: the parameter `sql-worker-password`, the migrator bootstrap made general for two logins, and `.WaitForCompletion(migrations)`.
  - The worker uses `AddPersistence` only, not Identity.
- **Locks:**
  - A Redis key per job, holding a run token.
  - The run is cancelled before the lock expires, so two runs never overlap.
  - Redis connection or timeout errors mean "skipped", logged and counted.
  - Each run catches its own failures, so one bad run never stops the worker.
- **Sweep (every 5 min):**
  - Per company, it flags open shifts older than the limit plus the 2-minute clock tolerance. So it never flags a shift that a trusted clock-out within the limit could still close, which keeps FR-12 and Phase 4's clock-out path consistent.
  - It also flags any open shift of an inactive employee: a clock-in can race a deactivation.
  - Each flag saves with its audit row (server time, marked not an attendance time). A shift changed meanwhile waits for the next run.
- **Cleanup (hourly):** per company, it deletes keys whose expiry has passed (compared with `SYSUTCDATETIME()`), in batches.
- **Audit query:** `GET /audit-events?from&to&actor&action&after&limit` for admins, keyset paging on (At, Id).
- **Test fixture:**
  - The fixture's worker runs with jobs off.
  - The job runner is tested in-process with the worker login, the fixture's Redis and a fake clock: the sweep flags once however often it runs; Redis stopped means the next run is skipped (spec test case 6).
  - Clocking-style serial collection.
- **Split:** 5e ships as 5e-1, the audit query, and 5e-2, the worker login, locks and jobs.
- **As built (5e-1):** `GET /api/v1/audit-events` reads the company's `AuditEvents`, newest first, with `from` and `to` as whole days in the company's zone (at most 31, between 2000 and 2999) and whole-value `actor` and `action` filters, ignoring case (the database's default collation) and trailing spaces (SQL Server's `=`). Platform events keep no read endpoint.
- **As built (5e-2):** as planned, with these choices (the in-process job tests use the real clock, since the sweep reads the database's clock).
  - The tolerance is the 2-minute `ClockRules.Tolerance`, measured on the database's clock. A flagged shift refuses every clock-out, so the margin covers a clock-out's time between reading its trusted time and committing. The design review showed that the trusted clock's skew bound does not hold when two providers agree.
  - `JobRunner` sits in Application, so it is unit-tested without a host; the sweep and the cleanup sit in Infrastructure, each a few queries under the company's session context; only the Redis adapter is in the worker, so the API does not depend on Redis.
  - Outcomes are `completed`, `lock-held`, `lock-unavailable` (the plan's "skipped", split so an alert can tell an outage from replicas taking turns), `timed-out` and `failed`, decided by which token fired. Runs stop 30 s before their lock expires.
  - Companies run one at a time, each run starting where the worker process's last run stopped, and one failing company does not stop the rest. The worker reads only the employee and key columns it needs.
  - The worker has no UPDATE on `Shifts` and no INSERT on `AuditEvents`, unlike the plan's grant: it flags through `security.FlagMissingClockOut` (`EXECUTE AS OWNER`), which decides the rule itself, flags, and writes the audit row with data built in SQL. The code review showed that a column grant limits columns, not values, and that caller-supplied audit data could break the audit view.
  - The dashboard counts the sweep's flags only, and the job counters start at 0, so the panels show data with the jobs off. The migrator's login setup is one `LoginBootstrapper` for both logins.

## Endpoints added

| Path | Who |
| --- | --- |
| `GET /employees`, `GET` and `PATCH /employees/{id}` | Admin |
| `POST /employees/import`, `/{id}/deactivate`, `/{id}/reactivate`, `/{id}/activation-code`, `/{id}/second-factor/reset` | Admin |
| `GET`, `POST /teams`, `PATCH /teams/{id}`, `PUT /teams/{id}/managers` | Admin |
| `GET /attendance/presence`, `GET /attendance/shifts` | Manager (own teams), admin |
| `POST /attendance/shifts`, `PATCH /attendance/shifts/{id}`, `POST /attendance/shifts/{id}/void` | Manager (own teams and self), admin |
| `GET /attendance/shifts/{id}/history` | Employee (own), manager, admin |
| `GET /audit-events` | Admin |

## Files (representative)

- **New hosts and projects:**
  - `src/Attendance.Gateway` (`Program.cs`, `appsettings.json`);
  - `tests/Attendance.Gateway.Tests`;
  - `src/Attendance.AppHost/observability/` (Prometheus config, Grafana provisioning and dashboard).
- **Shared:**
  - `src/Attendance.ServiceDefaults`: `ClientAddress` moved here, the 429 writer, the Prometheus OTLP exporter.
  - `src/Attendance.Api/Program.cs`: forwarded headers.
- **Domain:**
  - `Teams/Team.cs`;
  - `Shifts/Shift.cs` (`AddManual`, `Correct`, `Void`, `FlagForReview`);
  - `Employees/Employee.cs` (`TeamId`, `Reactivate`).
- **Application:**
  - `Teams/`, `Employees/` (list, edit, import, deactivate, reactivate, reset), `Corrections/`, `Attendance/` (presence, shifts), `Audit/` (query), `Jobs/` (sweep, cleanup, the `IJobLock` port).
  - Results are one per file, as today.
- **Infrastructure:**
  - EF stores and configurations;
  - migrations for both contexts;
  - `SecurityMigrations` (the policy helper, the jobs role, the procedure);
  - `AccountDirectory` (roles, deactivation, resets).
- **Worker:** `Program.cs`, `JobRunner`, the Redis lock adapter.
- **API:**
  - `Teams/`, `Employees/` (the existing file grows), `Corrections/`, `Attendance/`, `Audit/` endpoints;
  - `Policies.cs` (Manager);
  - the JSON context.
- **Reused:** `ManualTimeResolver`, `ClockTime.Manual`, `Shift.FlagIfOpenLongerThan`, `IIdempotencyStore` with staged completion, `AccountLocks`, `DbTransactions.InTransactionAsync`, `AddEmployeeHandler`, `ProblemCodes`, the ETag pattern of `CompanySettingsEndpoints`.

## Verification

- `dotnet build -c Release`: 0 warnings. All unit suites and the end-to-end suite pass on every PR; CI green; gitleaks passes locally before each push.
- **5a:** gateway tests; the end-to-end suite runs entirely through the gateway.
- **5b:** a clock-in shows up in Prometheus; in the walkthrough the Grafana dashboard shows every panel.
- **5c:**
  - an admin creates a team, adds and imports employees, and promotes a manager, who must then enrol MFA;
  - the 404 guard covers path, query and body ids;
  - a reset ends sessions at once and the old password stops working;
  - an authenticator reset forces enrolment again.
- **5d:**
  - the FR-14 cases for 2026 and 2027 through the API;
  - a double-submitted manual shift gives one shift;
  - a stale If-Match gives 412;
  - the employee sees the history, voided shifts included;
  - a manager sees only their teams.
- **5e:**
  - the sweep flags once and never early;
  - Redis stopped means a skipped run;
  - the worker login's rights are pinned;
  - the audit query pages correctly.
- **After 5e:** an `aspire run` walkthrough of the whole Phase 5 flow through the gateway, with Grafana open; then the docs (CLAUDE.md, README, threat model, spec decision log and the spec lines that change, the summary page, memory), and the gate report.

## Risks and notes

- **Scale:** five PRs is the largest phase so far. The gateway and metrics PRs are independent of the management work, so they can go first without blocking it.
- **Shared office address:** the gateway limit per client address must fit a whole office behind one address; the Phase 8 load test tunes it.
- **Gap until 5e (closed by 5e-2):** from 5c until the 5e sweep, a clock-in racing a deactivation can leave an open shift that nobody has flagged. It shows in the manager views.
- **Spec lines that change:** "the API is the only writer of attendance data" (the worker now flags shifts and deletes expired keys), the list of database users, and the observability line (local Prometheus and Grafana).
- **A lone company admin** who loses both their authenticator and their recovery codes still needs operator help; break-glass access stays in Phase 9.

## Not in this phase

- Phase 6: dummy month-lock, reopen and export endpoints (owner decision 2026-12-02), the retention purge and the one-person data export.
- Phase 7: the React screens, served through the gateway.
- Phase 8: alerts (the spec's list), load tests that tune the limits, sharing provider readings.
- Phase 9: production gateway networking, production monitoring, break-glass access.
