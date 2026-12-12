# Status

**Complete as a tested demo** (owner decision 2026-12-03). Phases 0 to 7 are merged. Phase 5 meets its gate in CI, and Phase 7 meets G2: every functional requirement passes in the browser ([G2 report](g2-report.md)). Phase 6 was trimmed to the core (owner decisions 2026-12-02): the payroll endpoints answer with samples, and admins export one person's data as a JSON file; there is no retention purge and no contract-end export or deletion. Phase 9 began with the first deployment on 2026-12-05: the demo runs in Azure Switzerland North, with its database in Italy North ([Production](production.md)). Phase 8 (hardening) and the rest of Phase 9 are [next steps](#next-steps). The phases and their gates are in section 7 of the specification.

| Phase | Delivered | Pull requests |
| --- | --- | --- |
| 0 Foundation | Repository, CI, Aspire AppHost, threat model | [#1](https://github.com/MrZakos/attendance/pull/1) |
| 1 Domain and trusted time | Shift and employee rules, DST, the time.now and time.foo clients behind `TrustedClock` | [#2](https://github.com/MrZakos/attendance/pull/2) |
| 2 Persistence and isolation | EF Core 11, row-level security, the API login, the migrations job, the idempotency store | [#3](https://github.com/MrZakos/attendance/pull/3) |
| 3 Identity and access | Accounts, sessions, MFA, recovery codes and passkeys, operator flows | [#4](https://github.com/MrZakos/attendance/pull/4), [#5](https://github.com/MrZakos/attendance/pull/5) |
| 4 Clocking API | Adding employees, clock-in and clock-out, status and timesheets | [#6](https://github.com/MrZakos/attendance/pull/6), [#7](https://github.com/MrZakos/attendance/pull/7) |
| 5 Management | Gateway and metrics; employees, teams, managers, resets and the CSV import; demo accounts; corrections and manager views; the audit log; the worker's jobs | [#8](https://github.com/MrZakos/attendance/pull/8) to [#21](https://github.com/MrZakos/attendance/pull/21) |
| 6 Payroll samples and data export | Payroll endpoints that answer with samples; one person's data as a JSON file | [#24](https://github.com/MrZakos/attendance/pull/24), [#25](https://github.com/MrZakos/attendance/pull/25) |
| 7 Web app | 7a: the app served by the API under a strict CSP, the client generated from the contract, password sign-in, the overview and About in German and English. 7b: every second step, activation, enrolment, the account page, signing in again before sensitive changes, and the operator's companies. 7c-1: the employee's clock, timesheet and shift history. 7c-2: the manager's presence and team shifts, and adding, correcting and voiding shifts. 7d-1: the admin's employees, resets, data export and CSV import. 7d-2 and 7d-3: the admin's teams, settings, audit log and payroll; the accessibility sweep; the G2 report and the closing documents | [#26](https://github.com/MrZakos/attendance/pull/26), [#27](https://github.com/MrZakos/attendance/pull/27), [#32](https://github.com/MrZakos/attendance/pull/32), [#35](https://github.com/MrZakos/attendance/pull/35), [#36](https://github.com/MrZakos/attendance/pull/36), [#37](https://github.com/MrZakos/attendance/pull/37) |
| 9 Hosting (first deployment) | The published setup made deployable: the database reached with managed identities and no password, forwarded headers behind Container Apps, the passkey domain from the gateway's address, the web build and the migrations run inside `aspire deploy`; Azure SQL in Italy North | [#47](https://github.com/MrZakos/attendance/pull/47) |

## Production readiness

The system is **complete as a tested demo, and not ready for paying customers yet**. The core protections are built and tested: company isolation, accounts with MFA, server-side sessions and rate limits. Hardening and hosting are the [next steps](#next-steps), Phases 8 and 9 of the specification.

## Implemented in the code, and tested

- **Company isolation:** the EF Core query filter plus SQL Server row-level security, least-privilege database logins, and a guard test that checks every id in the API contract answers 404 for another company.
- **Accounts:** built-in ASP.NET Core Identity, server-side sessions, MFA with authenticator apps, passkeys and recovery codes, lockout, one-time activation codes, operator flows.
- **Clocking:** two external Zurich time sources only, with validation, provider health, idempotency keys and correct DST handling.
- **Management:** adding employees one by one or by CSV import, listing, editing, deactivating and reactivating them; password and authenticator resets; teams and managers; manual shifts, corrections and voids with their history; who is clocked in now and team shifts with their marks.
- **Missing clock-outs:** flagged at the person's next clock action, by a clock-out past the limit, at once when the person is deactivated, or by the worker's sweep, which runs every 5 minutes and flags shifts past the limit plus 2 minutes; never closed with an invented time.
- **Background jobs:** a worker with its own least-privilege database login flags shifts nobody clocked out of and removes expired idempotency keys; a Redis lock keeps two copies of the worker from running the same job at once.
- **Audit:** an append-only audit log for clock actions, corrections, company changes, sign-ins and security events, which company admins read page by page.
- **Payroll samples:** month status, lock, reopen and a CSV or XLSX export at their real paths, so the front end can be built against them; they store nothing (owner decision 2026-12-02).
- **Data export:** one person's records as a JSON file for an access request: company admins only, audited, never a secret.
- **Front door:** a YARP gateway as the only public endpoint, with [rate limits](production.md#rate-limits) per client address, limits on requests in flight, body size and time, and trusted forwarded headers.
- **Secrets:** in the deployment every secret (the operator activation code and the Redis connection string) sits in Key Vault and reaches its app as a reference read with that app's own managed identity; each app gets its own role assignment, but it covers the whole vault, so any app with access can read every secret (an owner decision); the API only wraps keys, and the gateway has no access. The database needs no secret: the API and the worker sign in with their managed identities. A Key Vault key wraps the data protection key ring. CI publishes the Bicep and checks it on every pull request.
- **Security headers:** a self-only Content Security Policy with a fresh nonce on every page and `frame-ancestors 'none'`, `X-Content-Type-Options: nosniff` on every answer, and HSTS outside Development.
- **Web app (Phase 7):** the employee's clock (one tap, the time service's time, a running timer, missing clock-outs), timesheet (a month calendar by default, with each day's time and marks and the chosen day's shifts below, and day and week views) and each shift's history with every change, who made it and why; the manager's team pages: who is clocked in now, the team's shifts by team, person and mark, and adding, correcting and voiding shifts with a reason, asking which time is meant in the hour that repeats when the clocks go back; the admin's employee list by team and status, adding a person with the activation code shown once, editing the name and team, deactivating and reactivating, password and second-step resets, the data export download, and the CSV import with a template and a report of every refused line; the admin's teams with their managers, the company settings, the audit log with names, filters and links to the shifts and people, and the payroll samples with lock, reopen and both downloads; sign-in with an authenticator code, a recovery code or a passkey; activation; setting up the second step with the recovery codes shown once; the account page with passkeys and new recovery codes; a sign-in again before sensitive changes; the operator's companies with invitations, suspend and resume. In German and English, installable from the browser, with a client generated from the API contract.
- **Accessibility:** every screen the browser tests capture, in both languages on a phone and a desktop, passes axe-core's WCAG 2.0, 2.1 and 2.2 A and AA rules.
- **Demo:** one documented account per role, put back into its documented state by every migrations run, and switched off with one parameter.
- **Observability:** health checks, OpenTelemetry to the Aspire dashboard, and a local Prometheus and Grafana dashboard.
- **CI on every pull request:** a build with analyzers and warnings as errors; 940 .NET tests, 263 of them end to end against real SQL Server and Redis, and 308 web app tests (CI on #47); a secret scan. The live time-source contract tests run only by hand, with `ATTENDANCE_LIVE_TESTS=1`.
- **Security documentation:** a [STRIDE threat model](threat-model.md) and a [decision record](../DECISIONS.md).

## Next steps

The app is finished as a demo (owner decision 2026-12-03). What stands between it and paying customers:

| Area | What is missing | Phase |
| --- | --- | --- |
| Demo accounts | Start real customers on a fresh database with `demo-accounts` set to `false`. While the demo runs its credentials are public, also for a platform operator, and switching it off cannot reach admins that operator invited into other companies | Before real customers |
| Payroll | A real month lock and export: the endpoints answer with samples (owner decision 2026-12-02) | Not planned |
| Retention | No purge: records are kept, and the company's retention setting has no effect (owner decision 2026-12-02) | Not planned |
| Contract end | No export or deletion of a company's data when a customer leaves; it is done by hand in the database (owner decision 2026-12-02) | Not planned |
| Hardening | Pointing the repository's `main-gaurd` ruleset at `main` (an owner setting: it targets no branch, so nothing refuses a force-push or deletion of `main`); load test of the shift-change peak (shared time readings), which also tunes the apps' sizes and scale rules; security review and penetration test, outage drills, alerts, restore drill, runbooks | 8 |
| Supply chain | Dependency, licence and container scanning and an OWASP ZAP baseline in CI. gitleaks and Dependabot already run; CodeQL is free since the repository became public (2026-12-05) but is not set up yet | 8 (proposed; the specification sets no phase) |
| Hosting | Staging; deployments from GitHub Actions instead of a developer machine; monitoring and alerts beyond the container logs (Log Analytics) and the Aspire dashboard the Container Apps environment already has; a custom domain, which leaves passkeys made before it unusable; Azure SQL in Switzerland once the subscription may create servers there; a database that does not pause, since Aspire's free serverless offer pauses for the rest of the month once its allowance runs out (`BillOverUsage` or a paid tier). The first deployment is done ([Production](production.md)) | 9 |
| Secrets and keys | Protected storage for users' authenticator keys (Key Vault already wraps the data protection key ring in the deployment setup); before that, purge protection on the vault (Aspire leaves it off), because a purged key would then make every second factor unrecoverable, while today it only ends sessions; TLS and a rotated password on the provided Redis (an owner action) | 9 |
| Legal and launch | Signed data processing agreement; pilot and acceptance with the Zurich customer; how breaks of 30 min or more are recorded (D7, open with the owner); time.now's terms for commercial use (open with the owner) | 8, 9 |
| Local walkthrough | One run of the whole system with `aspire run` on the developer machine, the UI included; CI starts the same AppHost for every test | When the machine has memory free |
| Accessibility by a person | A check with the keyboard alone and a screen reader; the automated rules pass on every screen | 8 |

The specification's go-live test cases (section 8):

| Case | Status |
| --- | --- |
| The DST cases for 2026 and 2027 through the API | Spring forward, fall back and the repeated hour pass in CI with scripted provider times, and a provider answer inside the skipped hour is rejected. Manual times in the clock-change hours are refused or need their offset, tested through the API |
| The same idempotency key twice gives one shift; two keys in parallel give one 201 and one 409 | Passes in CI |
| A slow primary provider falls back; both failing gives 503, nothing written, the attempt audited | Passes in CI |
| A provider offset against the IANA rules, or more than 2 min off the server clock, is rejected | Passes; the alert comes in Phase 8 |
| Another company's ids answer 404 on every endpoint; raw SQL under another company returns no rows | Passes in CI |
| Clocking works with Redis stopped, and a job run is skipped meanwhile | Passes in CI |
| A month lock racing a correction: exactly one wins | Dropped: the month lock is a dummy (owner decision 2026-12-02) |
| Export totals equal the sum of instant differences | Dropped: the export is a dummy (owner decision 2026-12-02); the timesheet totals are tested |
| The missing clock-out sweep flags a shift once | Passes in CI |
