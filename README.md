# Attendance

Multi-tenant employee attendance system. Employees clock in and out; every clock time comes from an external Europe/Zurich time source and is stored with its UTC offset. Each company's data is isolated from every other company's.

- Specification, the source of truth: [Employee Attendance System - Specification and Implementation Plan](https://claude.ai/artifact/2Bn8VRswC8dcU11gqaxbWB)
- One-page summary: [Attendance System Summary](https://claude.ai/artifact/CeLc34fqBNeBV499VAE8mo)
- Decisions, alternatives, edge cases and limitations: [DECISIONS.md](DECISIONS.md)
- How Claude Code built it: [docs/claude-code.md](docs/claude-code.md)

## Production

Not deployed yet. These links are filled in after the first deployment (Phase 9):

| Environment | Link |
| --- | --- |
| Production app | _to be added after the first deployment_ |
| Production API (`/api/v1`) | _to be added after the first deployment_ |
| Staging | _to be added after the first deployment_ |

## Demo accounts

The system is presented as a demo proof of concept, so `aspire run` and every deployment have one ready-made account per role (owner decision, 2026-12-01). The migrations job creates them, and on every run puts them back into the state below.

| Role | Sign-in name | Password | Authenticator key |
| --- | --- | --- | --- |
| Platform operator | `demo@platform` | `Platform-Tour-2026` | `DEMOOPERATORDEMOOPERATORDEMOOPER` |
| Company admin of Demo AG | `admin@demo` | `Company-Tour-2026` | `DEMOADMINDEMOADMINDEMOADMINDEMOA` |
| Manager of "Demo team" | `manager@demo` | `Team-Tour-2026` | `DEMOMANAGERDEMOMANAGERDEMOMANAGE` |
| Employee in "Demo team" | `employee@demo` | `Staff-Tour-2026` | none; the employee signs in with the password only |

- **Authenticator app**: add each key once to an app such as Google Authenticator, Microsoft Authenticator or 1Password, by typing it or through its link:
  - operator: `otpauth://totp/Attendance:demo%40platform?secret=DEMOOPERATORDEMOOPERATORDEMOOPER&issuer=Attendance&digits=6`
  - admin: `otpauth://totp/Attendance:admin%40demo?secret=DEMOADMINDEMOADMINDEMOADMINDEMOA&issuer=Attendance&digits=6`
  - manager: `otpauth://totp/Attendance:manager%40demo?secret=DEMOMANAGERDEMOMANAGERDEMOMANAGE&issuer=Attendance&digits=6`

  The keys never change, so the app keeps working although the local database starts empty on every run.
- **Signing in**: `POST /auth/sign-in` with the sign-in name and password, then `POST /auth/sign-in/authenticator` with the app's current code (not for the employee).
- **One person per account at a time**: each code works once, so two people signing in as the same account close together refuse each other's codes for up to about a minute, and failed codes count towards the 15-minute lockout.
- **Anyone who can read this README can sign in to a deployment while the demo is on**, also as a platform operator. That operator can create, suspend and resume any company, and invite an admin into any company whose own admin has not activated yet. Visitors can change or break the demo; running the migrations job again, or `aspire run` locally, puts the four accounts, Demo AG and its team back, and removes passkeys and recovery codes visitors added to them.
- **Real customers start on a fresh database with the demo off**: deploy them with the AppHost parameter `demo-accounts` set to `false`, and never switch the demo on where real companies live. Setting `false` on a demo deployment deactivates the four accounts, ends their sessions, and then suspends Demo AG and every company the platform audit records as created by the demo operator, on the next migrations run; every later run with the demo off suspends them again. Admins it invited into other companies are out of its reach. The real operator, `operator@platform`, is never a demo account. Setting it back to `true` restores the four.

## Run locally

1. **Install the prerequisites**:

   | Tool | Version | Check |
   | --- | --- | --- |
   | .NET SDK | 11.0.100, pinned in `global.json` | `dotnet --version` |
   | Aspire CLI | 17.0.0: `dotnet tool install -g Aspire.Cli --version 17.0.0`. The AppHost build takes the Aspire dashboard and DCP from it | `aspire --version` |
   | Docker | Running. Aspire starts SQL Server 2022, Redis, Prometheus and Grafana as containers. SQL Server needs at least 2 GB of memory | `docker version` |
   | Node | 24 (`nvm use 24.14.0`), only from Phase 7 for the React app | `node --version` |

2. **Clone and start**:

   ```
   git clone https://github.com/MrZakos/attendance.git
   cd attendance
   aspire run
   ```

   The first start pulls the container images and takes a few minutes. The terminal prints the link to the Aspire dashboard.

3. **What starts**: the dashboard shows `sql`, `redis`, `migrations`, `api`, `gateway`, `worker`, `prometheus` and `grafana`.
   - `migrations` applies the schema, prepares the API's own database login and the [demo accounts](#demo-accounts), then finishes. The API starts after it, and the gateway after the API.
   - Browsers and clients use the gateway, http://localhost:5080; the API itself is internal.
   - The API's health check, which includes the database, is at http://localhost:5180/health; the gateway's own `/health` on port 5080 checks only the gateway.
   - The Scalar page at http://localhost:5080/scalar lists the endpoints, and the published contract is [`docs/openapi/v1.json`](docs/openapi/v1.json).
4. **Secrets**: the AppHost generates the SQL passwords, the operator's activation code (`operator-activation-code`) and Grafana's admin password (`grafana-admin-password`) as parameters. The dashboard shows them. Aspire keeps them in `%USERPROFILE%\.aspire\secrets\<UserSecretsId>\Development.json`, not in `dotnet user-secrets`.
5. **Sign in**: the [demo accounts](#demo-accounts) work at once. The real first operator is created by `migrations` too:
   1. Activate `operator@platform` with `POST /auth/activate` and the `operator-activation-code`.
   2. Sign in with `POST /auth/sign-in`, then enrol an authenticator app through `/auth/mfa/authenticator`, or a passkey through `/auth/passkeys`.

   Every POST, PUT, PATCH and DELETE needs the token from `GET /auth/antiforgery` in the `X-XSRF-TOKEN` header, with the cookies kept between calls. The token belongs to the signed-in user, so fetch it again after signing in. An authenticator app can be enrolled with plain HTTP calls; a passkey needs a WebAuthn client, such as a browser.
6. **Stop** with Ctrl+C.

### Using the API

The operator creates companies and invites each company's first admin.

The company admin manages employees and teams:
- `POST /api/v1/employees` adds an employee, who gets a one-time activation code to hand over. Personnel numbers use only A-Z, a-z, 0-9 and `- _ . /`, with at least one letter or digit.
- `POST /api/v1/employees/import` adds many at once from a `text/csv` file of at most 500 rows and 1 MB. The columns are personnel number, display name, sign-in name before the `@`, and an optional team name, separated by `,` or `;`, under the required header row `personnelNumber,displayName,localName,team`. The whole file is checked first: any problem, such as an unknown team, rejects it with every problem listed. Importing the same file again changes nothing. The gateway allows this route 3 minutes instead of 30 seconds.
- `GET /api/v1/employees` lists employees page by page, and `PUT /api/v1/employees/{id}` changes a name or team.
- `POST /api/v1/employees/{id}/deactivate` ends a person's access at once, and `/reactivate` restores it.
- `POST /api/v1/employees/{id}/activation-code` resets a forgotten password: every session ends, the old password and the person's passkeys stop working, and the answer carries a new activation code to hand over.
- `POST /api/v1/employees/{id}/second-factor/reset` removes a lost authenticator and the person's passkeys, so they can sign in with their password and enrol again. Both resets need the admin's two-step sign-in within the last 10 minutes.
- `POST /api/v1/teams` creates a team. An employee joins one through `teamId` when added.
- `PUT /api/v1/teams/{id}/managers`, with the team's `version` in `If-Match`, names a team's managers, who must then enrol a second factor.

An activated employee clocks:
- `POST /api/v1/me/clock-in` and `POST /api/v1/me/clock-out`. Each call sends a new UUID in the `Idempotency-Key` header, and a retry sends the same one.
- `GET /api/v1/me/status` and `GET /api/v1/me/timesheet?from=2026-12-01&to=2026-12-31` read the results back.

A manager fixes the shifts of their teams and their own; an admin, anyone's:
- `POST /api/v1/attendance/shifts` adds a manual shift: `employeeId`, a local `start` and `end` such as `2026-11-30T08:00`, and a `reason`. A time in the repeated autumn hour needs its offset (`2026-10-25T02:30+02:00`), and a time in the skipped spring hour is refused.
- `PATCH /api/v1/attendance/shifts/{id}` corrects the start, the end or both, and `POST /api/v1/attendance/shifts/{id}/void` voids it; both send the shift's `version` in `If-Match`. Each write needs a reason and an `Idempotency-Key`.
- `GET /api/v1/attendance/shifts?from=2026-11-01&to=2026-11-30` lists the shifts a manager or admin can see, page by page, with filters for an employee, a team and a mark (`missing-clock-out`, `manual`, `corrected`, `voided`), and `GET /api/v1/attendance/presence` shows who is clocked in now.
- `GET /api/v1/attendance/shifts/{id}/history` shows the original punches and every correction, with who made it and why. The employee can read it for their own shifts, and their timesheet lists a voided shift without counting it.
- `GET /api/v1/audit-events?from=2026-11-01&to=2026-11-30` gives a company admin the company's audit log, newest first, page by page, with filters for an actor and an action: clock actions, corrections, company and employee changes, and sign-ins.

Every time comes from time.now, or from time.foo when time.now fails.

Prometheus and Grafana start with the app. Open Grafana from its link on the dashboard to see the "Attendance core metrics" dashboard: requests, response times, rate-limit refusals, clock actions by outcome, time-source health, job runs and the shifts the sweep flagged.

## Production readiness

The system is **not ready for paying customers yet**. The core protections are built and tested: company isolation, accounts with MFA, server-side sessions and rate limits. Further security work, hosting and the remaining features are listed below and planned in Phases 5-9 of the specification.

### Implemented in the code, and tested

- **Company isolation:** the EF Core query filter plus SQL Server row-level security, a least-privilege database login, and a guard test that checks every id in the API contract answers 404 for another company.
- **Accounts:** built-in ASP.NET Core Identity, server-side sessions, MFA with authenticator apps, passkeys and recovery codes, lockout, one-time activation codes, operator flows.
- **Clocking:** two external Zurich time sources only, with validation, provider health, idempotency keys and correct DST handling. A forgotten clock-out is flagged at the person's next clock action.
- **Management so far:** adding employees one by one or by CSV import, listing, editing, deactivating and reactivating them; password and authenticator resets; teams and managers; manual shifts, corrections and voids with their history; who is clocked in now and team shifts with their marks.
- **Demo:** one documented account per role, put back into its documented state by every migrations run, and switched off with one parameter.
- **Background jobs:** a worker with its own least-privilege database login flags shifts nobody clocked out of and removes expired idempotency keys; a Redis lock keeps two copies of the worker from running the same job at once.
- **Audit:** an append-only audit log for clock actions, corrections, company changes, sign-ins and security events, which company admins read page by page.
- **Front door:** a YARP gateway as the only public endpoint, with rate limits per client address, limits on requests in flight, body size and time, and trusted forwarded headers.
- **Observability:** health checks, OpenTelemetry to the Aspire dashboard, and a local Prometheus and Grafana dashboard.
- **CI on every pull request:**
  - a build with analyzers and warnings as errors;
  - about 700 tests, 179 of them end to end against real SQL Server and Redis;
  - a secret scan.

  The live time-source contract tests are a separate workflow, scheduled nightly and runnable on demand.
- **Security documentation:** a [STRIDE threat model](docs/threat-model.md) and a [decision record](DECISIONS.md).

### Outstanding

| Area | What is missing | Phase |
| --- | --- | --- |
| Demo accounts | Start real customers on a fresh database with `demo-accounts` set to `false`. While the demo runs its credentials are public, also for a platform operator, and switching it off cannot reach admins that operator invited into other companies | Before real customers |
| Payroll hand-off | Dummy month-lock, reopen and export endpoints with sample answers (owner decision 2026-12-02), retention purge, one-person data export | 6 |
| User interface | React app in German and English, installable on phones | 7 |
| Security headers | HSTS, a self-only Content Security Policy, `X-Content-Type-Options`, `frame-ancestors 'none'` (specification section 5) | 7 (proposed; the specification sets no phase) |
| Hardening | Load test of the shift-change peak (shared time readings), security review and penetration test, outage drills, alerts, restore drill, runbooks | 8 |
| Supply chain | Dependency, licence and container scanning and an OWASP ZAP baseline in CI. gitleaks and Dependabot already run; CodeQL needs paid GitHub Advanced Security on a private repository | 8 (proposed; the specification sets no phase) |
| Hosting | Azure Switzerland North: Container Apps, Azure SQL Database, Key Vault; staging and production; migrations as a job; trusted networks for forwarded headers; the production passkey domain and a non-default operator sign-in name; production monitoring; the worker's database identity in `attendance_jobs`, like the API's in `attendance_app` | 9 |
| Secrets and keys | Key Vault for the data protection key ring, then protected authenticator keys; TLS and a rotated password on the provided Redis (an owner action) | 9 |
| Legal and launch | Signed data processing agreement; pilot and acceptance with the Zurich customer; how breaks of 30 min or more are recorded (D7) | 8, 9 |

The specification's go-live test cases (section 8):

| Case | Status |
| --- | --- |
| The DST cases for 2026 and 2027 through the API | Spring forward, fall back and the repeated hour pass in CI with scripted provider times, and a provider answer inside the skipped hour is rejected. The manual entry in the skipped hour reaches the API with manual shifts in 5d; the domain tests cover it for 2026 |
| The same idempotency key twice gives one shift; two keys in parallel give one 201 and one 409 | Passes in CI |
| A slow primary provider falls back; both failing gives 503, nothing written, the attempt audited | Passes in CI |
| A provider offset against the IANA rules, or more than 2 min off the server clock, is rejected | Passes; the alert comes in Phase 8 |
| Another company's ids answer 404 on every endpoint; raw SQL under another company returns no rows | Passes in CI |
| Clocking works with Redis stopped, and a job run is skipped meanwhile | Passes in CI |
| A month lock racing a correction: exactly one wins | Dropped: the month lock is a dummy (owner decision 2026-12-02) |
| Export totals equal the sum of instant differences | Dropped: the export is a dummy (owner decision 2026-12-02); the timesheet totals are tested |
| The missing clock-out sweep flags a shift once | Passes in CI |

## Test

```
dotnet test -c Release
```

- `tests/Attendance.Domain.Tests`:
  - shift rules and the missing clock-out limit; manual shifts, corrections and voids, with their revisions and the 24-hour limit;
  - DST cases for 2026 and 2027, with manual times in the skipped and repeated hours;
  - month lengths;
  - sign-in names and company codes;
  - team names.
- `tests/Attendance.Application.Tests`:
  - `TrustedClock`: validation, failover, provider health, server-clock skew, metrics;
  - the platform, company-settings, employee, team and clocking handlers, with fakes: stored and released answers, refusals before the key is claimed, flagging and timesheet totals, and the Manager role following the team links.
  - the correction handlers, with fakes: who may change which shift, reasons, the clock-change hours of 2026 and 2027, times later than now, overlaps, versions and replays, and the shift history;
  - the manager views, with fakes: pages with names and cursors, the checks on limits, ranges and cursors, and reach for employees and teams;
- `tests/Attendance.Infrastructure.Tests`:
  - the time.now and time.foo adapters against recorded bodies, timeouts, cancellation and the no-retry registration;
  - the SQL Server id order and the company carried by a pooled context;
  - TOTP against the RFC 6238 vectors, activation-code and recovery-code formats, and the password rules.
  - The live contract tests run only with `ATTENDANCE_LIVE_TESTS=1`.
- `tests/Attendance.Api.Tests`: the production cookie settings, the MFA and passkey rules (the 10-minute rule for sensitive changes included), problem codes, the JSON context and the Idempotency-Key header.
- `tests/Attendance.Gateway.Tests`: the gateway on a real Kestrel against a stub API: the per-address allowance, requests in flight, body size, the time limits (the import route's included), its own health, and the client address it forwards; plus the address grouping and the trusted forwarded headers shared with the API.
- `tests/Attendance.Architecture.Tests`: the layer rules (Domain, then Application, then Infrastructure; no layer depends on a host).
- `tests/Attendance.EndToEnd.Tests` needs Docker. It starts the whole AppHost once through Aspire.Hosting.Testing, with real SQL Server and Redis containers, and checks:
  - company isolation: the query filter and row-level security;
  - pooled and killed connections, insert-only evidence, shift constraints, DST round trips and the idempotency store;
  - activation, sign-in, lockout, authenticator and recovery codes, sessions and sign-out, antiforgery, roles, operator actions and company settings, through a browser-like client;
  - passkeys, through a software authenticator: P-256, `none` attestation, CBOR;
  - adding, listing, editing, deactivating and reactivating employees;
  - the CSV import: added rows with codes, a repeated import changing nothing, a file rejected whole for unknown teams, bad rows or an admin's name, the content type, UTF-8 and size limits, and 500 rows in under 30 seconds;
  - the demo accounts: the README's values sign in, the migrations job repairs what visitors break, a second run changes nothing, and switching off refuses all four;
  - password and authenticator resets: sessions, the old password, a lockout, a half-done two-step sign-in, passkeys, re-enrolment, and resets or factor changes from a session with an old security stamp;
  - teams and managers: a new manager having to enrol a second factor, a manager of two teams keeping the role, and a stray role removed at the next change;
  - another company's ids answering 404 for every id in the contract;
  - the OpenAPI document against `docs/openapi/v1.json`;
  - corrections: the 2026 clock-change hours and the refusals of both years, a double submit, versions, overlaps, a manager's reach, and the employee's history and timesheet after a correction and a void;
  - manager views: a team's shifts with marks and pages, two shifts sharing a start, filters outside reach, and who is clocked in now;
  - the worker jobs: the sweep flags an overdue shift once and never early, and an inactive employee's open shift; a run is skipped while another holds the lock or Redis is stopped; the cleanup works in batches; the worker login's rights and the company list;
  - the audit log: pages newest first, events sharing a time paged by id, the actor and action filters, another company's events kept out, and admins only;
  - clocking against fake time providers: client times ignored, retries and parallel keys, a slow or wrong provider, both providers down, the 2026 and 2027 clock changes, status and timesheets, the missing clock-out limit, the per-user limit, and clocking with Redis stopped.

## Documentation

| File | Holds |
| --- | --- |
| [`DECISIONS.md`](DECISIONS.md) | Decisions with the alternatives weighed, edge cases and their handling, deliberate exclusions, known limitations |
| [`docs/claude-code.md`](docs/claude-code.md) | How Claude Code was used, the evidence per pull request, and where its output needed review or a person |
| [`CLAUDE.md`](CLAUDE.md) | The rules Claude Code follows in this repository |
| [`.claude/`](.claude/) | The approved work plans, the independent reviewer's brief, and a snapshot of the project memory |
| [`docs/threat-model.md`](docs/threat-model.md) | STRIDE threat model |
| [`docs/openapi/v1.json`](docs/openapi/v1.json) | The published API contract |

## Layout

| Path | Holds |
| --- | --- |
| `src/Attendance.AppHost` | Aspire orchestration: SQL Server, Redis, migrations, API, gateway, worker, Prometheus, Grafana |
| `src/Attendance.ServiceDefaults` | OpenTelemetry, health checks, service discovery, HTTP resilience, forwarded headers, rate-limit answers |
| `src/Attendance.Domain`, `Application`, `Infrastructure` | The layers |
| `src/Attendance.Api` | Minimal API host: `/auth` for sign-in, versioned business endpoints under `/api/v1`; internal |
| `src/Attendance.Gateway` | YARP gateway: the only published endpoint, rate limits per client address and in flight |
| `src/Attendance.Worker` | Scheduled jobs |
| `src/Attendance.MigrationService` | Applies EF Core migrations and prepares the API login, then exits |
| `tests/` | Unit, architecture and end-to-end tests |
| `docs/` | Threat model, API contract, how Claude Code was used |
| `.claude/` | Claude Code work plans, reviewer brief, memory snapshot |

## Status

Phase 5, management, is in progress. Merged so far:
- 5a: the gateway;
- 5b: the metrics;
- 5c-1: teams and managers;
- 5c-2: employee list, edit, deactivation and reactivation;
- 5c-3: password and authenticator resets;
- 5c-4: the CSV import;
- personnel numbers limited to A-Z, a-z, 0-9 and `- _ . /`;
- 5d-1: manual shifts, corrections and the shift history;
- 5d-2: presence and team shifts for managers;
- 5e-1: the audit log for admins;
- 5e-2: the worker jobs (the missing clock-out sweep and the idempotency cleanup), their database login and Redis locks;
- the demo accounts;
- a fix for a killed pooled connection.

Phase 5's code is complete. Next come the local walkthrough, the docs and the gate report. The last step of Phase 5 turns this README into a welcome page with architecture diagrams. The phases and their gates are in section 7 of the specification.
