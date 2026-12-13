# Development

Running the system on your machine, the tests and CI. The short version is in the [README](../README.md#run-locally).

## Run locally

1. **Install the prerequisites**:

   | Tool | Version | Check |
   | --- | --- | --- |
   | .NET SDK | 11.0.100, pinned in `global.json` | `dotnet --version` |
   | Aspire CLI | 17.0.0: `dotnet tool install -g Aspire.Cli --version 17.0.0`. The AppHost build takes the Aspire dashboard and DCP from it | `aspire --version` |
   | Docker | Running. Aspire starts SQL Server 2022, Redis, Prometheus and Grafana as containers. SQL Server needs at least 2 GB of memory | `docker version` |
   | Node | 24.22.3, pinned in `web/attendance-web/.nvmrc` (with nvm: `nvm install 24.22.3`, then `nvm use 24.22.3`). `aspire run` installs the app's packages with `npm ci` and starts its dev server with the Node on PATH. It checks that Node against `engines.node` in the app's `package.json` first, and a Node outside that range, or none, stops it at once with a message saying what it found. To keep another version as the machine-wide one, put 24.22.3 first on PATH in that terminal only, for example `$env:Path = "$env:NVM_HOME\v24.22.3;$env:Path"` in PowerShell with nvm for Windows | `node --version` |

2. **Clone and start**:

   ```
   git clone https://github.com/MrZakos/attendance.git
   cd attendance
   aspire run
   ```

   The first start pulls the container images and takes a few minutes. The terminal prints the link to the Aspire dashboard.

3. **What starts**: the dashboard shows `sql`, `redis`, `migrations`, `api`, `gateway`, `worker`, `web`, `prometheus` and `grafana`.
   - The app opens at http://localhost:5173: `web` is the Vite dev server, and it forwards `/api` and `/auth` to the gateway. The gateway serves the built app too once `npm run build` has run in `web/attendance-web` before the API started (restart `api` after the first build); until then it answers `/` with 404 `web-app-not-built`. To start without the dev server, set the environment variable `Web__DevServer=false` first.
   - `migrations` applies the schema, prepares the API's and the worker's database logins and the [demo accounts](../README.md#demo-accounts), then finishes. The API and the worker start after it, and the gateway after the API.
   - Browsers and clients use the gateway, http://localhost:5080; the API itself is internal.
   - The API's health check, which includes the database, is at http://localhost:5180/health; the gateway's own `/health` on port 5080 checks only the gateway.
   - The Scalar page at http://localhost:5080/scalar lists the endpoints, and the published contract is [`docs/openapi/v1.json`](openapi/v1.json).
   - Grafana opens from its link on the dashboard, with the "Attendance core metrics" dashboard: requests, response times, rate-limit refusals, clock actions by outcome, time-source health, job runs and the shifts the sweep flagged.
4. **Secrets**: the AppHost generates the SQL passwords, the operator's activation code (`operator-activation-code`) and Grafana's admin password (`grafana-admin-password`) as parameters. The dashboard shows them. Aspire keeps them in `%USERPROFILE%\.aspire\secrets\<UserSecretsId>\Development.json`, not in `dotnet user-secrets`.
5. **Sign in**: the [demo accounts](../README.md#demo-accounts) work at once, in the app at http://localhost:5080 or through the API. The real first operator is created by `migrations` too:
   1. Activate `operator@platform` on the app's activation page (`/activate`) with the `operator-activation-code`, or with `POST /auth/activate`.
   2. Sign in; the app then sets up the second step, an authenticator app or a passkey. Through the API: `POST /auth/sign-in`, then `/auth/mfa/authenticator` or `/auth/passkeys`.

   Every POST, PUT, PATCH and DELETE needs the token from `GET /auth/antiforgery` in the `X-XSRF-TOKEN` header, with the cookies kept between calls. The token belongs to the signed-in user, so fetch it again after signing in. An authenticator app can be enrolled with plain HTTP calls; a passkey needs a WebAuthn client, such as a browser.
6. **Stop** with Ctrl+C.

## Tests

```
dotnet test -c Release
```

The web app's tests run with Node 24.22.3:

```
cd web/attendance-web
npm ci
npm test
```

- `tests/Attendance.Domain.Tests`:
  - shift rules and the missing clock-out limit; manual shifts, corrections and voids, with their revisions and the 24-hour limit;
  - DST cases for 2026 and 2027, with manual times in the skipped and repeated hours;
  - month lengths;
  - sign-in names and company codes;
  - team names;
  - ids that sort in SQL Server's order.
- `tests/Attendance.Application.Tests`:
  - `TrustedClock`: validation, failover, provider health, server-clock skew, metrics;
  - the platform, company-settings, employee, team and clocking handlers, with fakes: stored and released answers, refusals before the key is claimed, flagging and timesheet totals, and the Manager role following the team links;
  - the correction handlers, with fakes: who may change which shift, reasons, the clock-change hours of 2026 and 2027, times later than now, overlaps, versions and replays, and the shift history;
  - the manager views and the audit query, with fakes: pages, names and cursors, the checks on limits, ranges and cursors, and reach for employees and teams;
  - the job runner: every outcome, the lock's budget, and the metrics starting at 0;
  - the data export, with fakes: an unknown employee or a failed read writes no audit row, a finished export writes exactly one, actors read as self, a name or the system, what the person did to others keeps only the time and the action, clock events and corrections land on their shifts, and shifts come out in time order.
- `tests/Attendance.Infrastructure.Tests`:
  - the time.now and time.foo adapters against recorded bodies, timeouts, cancellation and the no-retry registration;
  - the SQL Server id order and the company carried by a pooled context;
  - TOTP against the RFC 6238 vectors, activation-code and recovery-code formats, and the password rules;
  - the job's company cursor: a failing company does not stop the rest, and a cut-short run resumes where it stopped.
  - The data export's audit read keeps one SQL shape, with a single JSON parameter, for 3 or 3,000 shifts.
  - The live contract tests run only with `ATTENDANCE_LIVE_TESTS=1`.
- `web/attendance-web` (Vitest): the antiforgery token (shared, sent on writes only, dropped after a 401 and retried once after a refusal), problem messages, the return path after sign-in, the first language and both languages' texts, times in the company's zone, the sign-in page with every second step and the demo accounts' buttons (shown only while the API lists them, and never when signing in again), activation and the password rules, enrolment with the recovery codes, the account page, the sign-in again before a change (someone else's passkey reloads the app), the operator's companies, the clock (a key kept while an answer may have gone through and dropped once the status shows the action took effect, after 10 minutes or when the other action is tapped, a new one after a final answer, one retry when the server was busy, a countdown while the time service is down, a start entered by hand), the timesheet periods (Monday weeks, whole months, today in the company's zone, a broken address falling back), the month calendar (each day's time and marks, the chosen day's shifts below without a new request, one tab stop, arrow keys kept inside the month), each shift's history (an open shift, a void), the admin's employee list, adding a person, edits with a second save after a sign-in changed the version, deactivation, resets and the data export, the CSV import's checks and reports, the teams page with its name and manager dialogs, the settings form (only changed fields, ranges, a 412), the audit log (names and labels, the action and person filters, links that lead back, details, paging), the payroll samples (lock, reopen with a reason, both downloads, month navigation), the offset in the hour that repeats, the reads worth retrying, the app's pages and the navigation, and a failed sign-out.
- `tests/Attendance.Api.Tests`: the OpenAPI document against `docs/openapi/v1.json`, in process; the web app's hosting: a fresh nonce on every page, no spelling of the page's path without its policy, assets cached for a year and missing ones answered before authentication, the paths kept for the API, and a missing build; the production cookie settings, the MFA and passkey rules (the 10-minute rule for sensitive changes included), problem codes, the JSON context and the Idempotency-Key header; the demo accounts' list, given only while the demo is on; the payroll samples: month values, the sample table, the CSV file and the XLSX workbook, checked by the Open XML validator; the data export's file name, and a walk over its types that finds no secret field.
- `tests/Attendance.Gateway.Tests`: the gateway on a real Kestrel against a stub API: the per-address allowance, requests in flight, body size, the time limits (the import route's included), its own health, the client address it forwards, the security headers, and reading assets outside the token bucket but not outside the requests in flight; plus the address grouping and the trusted forwarded headers shared with the API.
- `tests/Attendance.Architecture.Tests`: the layer rules (Domain, then Application, then Infrastructure; no layer depends on a host), and that the README shows the AppHost's `Program.cs` exactly as it is.
- `tests/Attendance.EndToEnd.Tests` needs Docker. It starts the whole AppHost once through Aspire.Hosting.Testing, with real SQL Server and Redis containers, and checks:
  - company isolation: the query filter and row-level security;
  - pooled and killed connections, insert-only evidence, shift constraints, DST round trips and the idempotency store;
  - activation, sign-in, lockout, authenticator and recovery codes, sessions and sign-out, antiforgery, roles, operator actions and company settings, through a browser-like client;
  - passkeys, through a software authenticator: P-256, `none` attestation, CBOR;
  - adding, listing, editing, deactivating and reactivating employees;
  - the CSV import: added rows with codes, a repeated import changing nothing, a file rejected whole for unknown teams, bad rows or an admin's name, the content type, UTF-8 and size limits, and 500 rows in under 30 seconds;
  - the demo accounts: the README's values sign in with the password alone, a manager a visitor makes in Demo AG still needs a second step, the migrations job repairs what visitors break (second steps they add included), a second run changes nothing, and switching off refuses all four;
  - password and authenticator resets: sessions, the old password, a lockout, a half-done two-step sign-in, passkeys, re-enrolment, and resets or factor changes from a session with an old security stamp;
  - teams and managers: a new manager having to enrol a second factor, a manager of two teams keeping the role, and a stray role removed at the next change;
  - another company's ids answering 404 for every id in the contract;
  - the AppHost model: the web dev server's folder and port, and the switch that leaves it out; the API and migrations reading the same demo switch;
  - the web app in Chromium: the page loads under its policy with no violation, deep links, paths outside the app and the page template never served without its policy, the first language and the switch, the manifest and icons, sign-in, one click on a demo account, a wrong password and sign-out, with screenshots in German and English on a phone and a desktop;
  - the operator's way in Chromium (FR-01): the operator signs in with the authenticator, creates a company and invites its admin; the admin activates, sets up an authenticator app, keeps the recovery codes and signs in with one; suspend and resume refuse and allow sign-in;
  - the clock in Chromium on New York time, showing Zurich times (FR-05 to FR-12, FR-21): a double tap records one shift; a clock request carries no body; a clock-out whose answer is lost is retried with the same key and records once; with both time services down nothing is recorded and the refusal is audited, then the same tap succeeds; a clock-out past the limit is refused and the shift shows as missing its clock-out; day, week and month totals agree;
  - passkeys in Chromium's virtual authenticator: a passkey as the second step, and removing a passkey after signing in again with it;
  - the admin's screens in Chromium (FR-02 to FR-04, FR-16 to FR-20, FR-22): adding, deactivating and resetting employees, the import, the data export; teams with a taken name, a rename and two managers; the settings with the retention statement; the audit log naming who clocked in, corrected, exported and signed in, its filters and the way to the shift and back; the payroll samples with both downloads;
  - accessibility: axe-core's WCAG A and AA rules on every screenshot, in both languages on a phone and a desktop;
  - the session's description of the person: company, zone, sign-in time and second-factor state;
  - corrections: the 2026 clock-change hours and the refusals of both years, a double submit, versions, overlaps, a manager's reach, and the employee's history and timesheet after a correction and a void;
  - manager views: a team's shifts with marks and pages, two shifts sharing a start, filters outside reach, and who is clocked in now;
  - the worker jobs: the sweep flags an overdue shift once and never early, and an inactive employee's open shift; a run is skipped while another holds the lock or Redis is stopped; the lock's expiry and release; the cleanup works in batches; the worker login's exact rights and the flag procedure's rule;
  - the audit log: pages newest first, events sharing a time paged by id, the actor and action filters, another company's events kept out, and admins only;
  - the payroll samples: every month stays open whatever a lock answers, reopen reasons, both export files, admins only, and no audit rows;
  - the data export: the contents, the headers and one audit row, no stored secret anywhere in the file, a manager's action on a colleague cut to the time and the action, a deactivated employee, admins only, and 2,500 shifts in one answer;
  - clocking against fake time providers: client times ignored, retries and parallel keys, a slow or wrong provider, both providers down, the 2026 and 2027 clock changes, status and timesheets, the missing clock-out limit, the per-user limit, and clocking with Redis stopped.

## CI

| Workflow | When | What |
| --- | --- | --- |
| [CI](../.github/workflows/ci.yml) | Every pull request, and pushes to `main` | The web app first: `npm ci`, Prettier, oxlint, the type check, Vitest, the check that the generated client matches the contract, and the build into the API. Then restore and build with analyzers and warnings as errors, and every test: the unit suites and the end-to-end suite against real SQL Server and Redis containers through Aspire, with the browser tests in Chromium; the screenshots are uploaded as an artifact. `aspire publish` writes the deployment Bicep, which is compiled with `az bicep build`, checked by `.github/scripts/check-published-bicep.py` and uploaded as an artifact. A gitleaks secret scan of every commit in the branch |
| Dependabot | Weekly | NuGet, npm (each release at least 14 days old; no major updates of TypeScript or of `@types/node`, which follows the Node 24 runtime) and GitHub Actions updates |

Pull requests are merged as one commit once CI is green and an independent review finds nothing above minor. Up to #47 GitHub squash-merged them; #48 was squashed locally and rebase-merged by GitHub, which wrote the owner's personal address as its committer; since #49 the commit is squashed locally and `main` fast-forwarded to it, which keeps the owner's personal email out of the commit (CLAUDE.md, Rules). On 2026-12-13 the repository was recreated with the same history and the noreply address in every commit. Pull request numbers restarted at #1, so #1 to #58 in older text refer to the first repository.
