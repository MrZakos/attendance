# Decisions

This file records why the system is built the way it is: the decisions, the alternatives that were weighed, the edge cases and how they are handled, what was left out on purpose, and the known limitations.

Sources:
- the decision table and log in section 9 of the [specification](https://claude.ai/artifact/2Bn8VRswC8dcU11gqaxbWB);
- the approved work plans in [`.claude/plans/`](.claude/plans/);
- the pull request descriptions;
- the binding rules in [`CLAUDE.md`](CLAUDE.md).

Dates are absolute. "Owner" is the product owner who answered every decision prompt.

## 1. Product and architecture decisions (D1-D12, 2026-11-30)

Each decision was put to the owner as a prompt with a recommended default. When they were answered on 2026-11-30, eleven defaults were accepted and D7 changed. Later that day D1's fallback changed from Azure Maps to time.foo.

| # | Decision | Chosen | Alternatives weighed | Why |
| --- | --- | --- | --- | --- |
| D1 | External time source | time.now first, time.foo as fallback (both free, no key). **Changed:** the default fallback, Azure Maps, was dropped because it needs a paid Azure account | time.now only; Azure Maps only; Swiss official time from the METAS NTP servers, converted in code | Every clock action needs a trusted time. Probes on 2026-11-30 showed two of four free APIs failing, so two independent providers are needed, and two that agree outvote a drifting server clock |
| D2 | No time source answers | Refuse with "try again" (503, `Retry-After: 5`), record nothing, audit the attempt. A manager can add the shift by hand with a reason (Phase 5d) | Bridge outages of up to 5 min from the last external reading plus elapsed time, flagged; accept the server time, flagged | Keeps the rule "external time only"; the alternatives record times that are not external |
| D3 | Tenant isolation | One shared database; `TenantId` on every row; EF Core query filter **plus** SQL Server row-level security; cross-company tests on every endpoint | A database per company (strongest, per-company restore, higher cost, one migration run per database); shared plus dedicated databases for large customers | Cost and operations stay low, while two independent layers keep companies apart |
| D4 | Hosting and data location | Azure Switzerland North (Zurich): Container Apps, Azure SQL Database, Key Vault (Phase 9) | An Azure EU region; container images only, cloud chosen later | Swiss HR data, latency, contracts |
| D5 | Sign-in | Built-in ASP.NET Core Identity 11: password, MFA (authenticator app, passkeys), one-time activation codes, same-origin cookie; company SSO later | Microsoft Entra External ID (managed, SSO-ready, per-user pricing, an external dependency); self-hosted Keycloak | No external dependency or per-user cost, full control of the security model and of the tests |
| D6 | Where employees clock | Their own phone or computer, signed in personally, as an installable web app | A shared kiosk tablet with a personal PIN; both | Personal accounts make "who clocked" provable; no hardware to run |
| D7 | Breaks | **Changed:** no break tracking; payroll deducts fixed breaks | Clock out and back in, the gap being the break (the default); start and end break buttons inside a shift | The customer's payroll already deducts fixed breaks. Swiss records must still show breaks of 30 min or more; the customer documents them another way (open with the owner) |
| D8 | Forgotten clock-outs | Flag shifts open longer than a company limit (14 h by default, the Swiss day-and-evening span); never invent an end time; managers correct with a mandatory reason; originals kept and visible | Automatic clock-out at a set time, flagged; employee requests with manager approval | An invented end time would be a fabricated record; corrections keep both versions for audit |
| D9 | Payroll hand-off | **Changed:** dummy month-lock, reopen and export endpoints with sample answers (owner decision 2026-12-02) | A monthly lock after review, then CSV and XLSX per shift and per day, reopening with a reason (the first choice); export at any time without locks; direct integration with the customer's payroll software | Payroll stays outside the product; the screens can still be built against the endpoints |
| D10 | Scope of v1 | Core attendance only | Add planned shifts (about 3-4 weeks), absences (about 2-3 weeks) or working-time-law warnings (about 1-2 weeks) | Each module adds weeks; the customer needs attendance first |
| D11 | CQRS implementation | Small in-house command and query handlers, injected straight into endpoints | Mediator 3.0.2 (MIT, source-generated); WolverineFx (MIT, adds messaging); MediatR 15 ruled out (RPL-1.5 or a paid licence) | No dependency, no licence risk, nothing hidden between an endpoint and its handler |
| D12 | Redis locks | Scheduled jobs only; clocking relies on SQL guarantees and never waits for Redis | Also a per-employee lock around clock-in and clock-out; no Redis at all (SQL Server app locks for jobs) | Locks only where justified. Clocking keeps working with Redis down (`ClockingWorksWhileRedisIsStopped`) |

## 2. Later owner decisions

| Date | Decision | Effect |
| --- | --- | --- |
| 2026-11-30 | Production Redis is the provided Redis Cloud instance (Azure East US) | Job locks only; the cache stays in memory; the connection string lives only in secrets |
| 2026-11-30 | The system sends no email | Admins hand over one-time activation codes for new accounts and for resets; flags show in the app |
| 2026-11-30 | "Segment" renamed "shift" | A shift is one clock-in to its clock-out |
| 2026-11-30 | Enable TLS on the provided Redis instance | Owner action, still open (see section 6) |
| 2026-11-30 | Sign-in name `name@companycode`, for example `anna.meier@muster` | Names are unique within a company; the code `platform` is kept for operators |
| 2026-11-30 | Sessions end after 12 hours unused, or 7 days after sign-in | Sliding session with a fixed maximum, checked on the server |
| 2026-11-30 | Employee MFA is off by default | A company admin can switch it on; managers, admins and operators always need it |
| 2026-12-01 | Sign-out ends that device's session at once | Sessions live on the server; the cookie holds only a key |
| 2026-12-01 | The operator adds a company admin only while the company has no activated admin | Checked under one company lock; one invitation pending at a time |
| 2026-12-01 | Phase 4 adds one employee at a time | The whole flow can be tried before Phase 5 |
| 2026-12-01 | A manager may fix their own shifts, like anyone else's | The audit log shows it (Phase 5d) |
| 2026-12-01 | A CSV import with an unknown team name is rejected whole, listing the names | Nothing is half-imported (Phase 5c-4) |
| 2026-12-01 | Admins can reactivate employees | Reactivation restores access, not manager links |
| 2026-12-01 | A password reset (a new activation code) ends all of the person's sessions at once | Phase 5c-3; the old password, the passkeys and any lockout go too |
| 2026-12-01 | Add a YARP gateway with rate limits, and Prometheus and Grafana with a few core metrics | Gateway in Phase 5a, metrics in 5b; Prometheus and Grafana run locally only, production monitoring is decided in Phase 9 |
| 2026-12-01 | Heavy test runs in CI, one local walkthrough after Phase 5e | The developer machine ran critically low on memory during a local `aspire run` |
| 2026-12-01 | The README becomes a welcome page with Mermaid architecture diagrams as the last step of Phase 5 | Diagrams change in the same pull request as the code |
| 2026-12-01 | One ready-made demo account per role, locally and in deployments, with fixed passwords and authenticator keys in the README | The system is presented as a demo proof of concept; real customers start on a fresh database with `demo-accounts=false` |
| 2026-12-01 | An admin signs in again with two steps before resetting someone's password or authenticator, when their last sign-in is over 10 minutes old | The rule for removing your own passkey; a left-open admin session cannot take over an employee's account (Phase 5c-3) |
| 2026-12-02 | Personnel numbers use only A-Z, a-z, 0-9 and - _ . /, with at least one letter or digit | Letters from other alphabets, long dashes, spaces and invisible characters cannot make two numbers look alike in lists or exports; a form or CSV line with any other character is refused and listed |
| 2026-12-02 | No real payroll: Phase 6's month lock, reopen and CSV/XLSX export become dummy endpoints with fixed sample answers; nothing is stored, no month is locked, and corrections are never blocked | Changes D9; the screens can still be built against the endpoints |
| 2026-12-02 | The Phase 5 docs and the gate report come before the local walkthrough | The walkthrough runs when the machine has memory free, and then also checks the finished README |
| 2026-12-02 | No retention purge: FR-19 is dropped, so the focus stays on the core features | Nothing deletes clock events, corrections or audit entries; the company's `RetentionYears` setting is stored but has no effect; the worker keeps its two jobs |
| 2026-12-02 | No export or deletion of a company's data at contract end | If a customer leaves, its data is removed by hand in the database |
| 2026-12-02 | One person's data export (FR-20) is a single JSON file | Phase 6b; an admin downloads it when an employee asks for their data |
| 2026-12-02 | The web app uses MUI's standard look, with no mock-ups first | Each UI pull request comes with German and English screenshots, phone and desktop, which the owner approves before it merges |
| 2026-12-02 | Screens for all four roles, the platform operator included | Phase 7b adds a company list endpoint for the operator |
| 2026-12-02 | Main colour deep blue #1F4E79; the app is named "Attendance" | The theme, the manifest and the clock icon use them |

## 3. Technical decisions made while building

| Area | Chosen | Alternative weighed | Why |
| --- | --- | --- | --- |
| Data contexts | Two EF Core contexts: `AttendanceDbContext` (company tables, row-level security) and `AccountsDbContext` (Identity, sessions, activation codes, platform audit, data protection keys) | One context | Sign-in happens before the company is known, so the account tables cannot sit behind the company filter |
| Company context in SQL | `TenantSessionContextInterceptor` sets `SESSION_CONTEXT(N'TenantId')` read-only on every connection open; `ConnectRetryCount=0`; a connection that cannot take the company is closed | Setting it per command | One place, impossible to forget. SqlClient never reconnects behind the interceptor's back, and no query ever runs without the company |
| Database rights | The API connects as `attendance_api` (role `attendance_app`) with per-table grants; `ClockEvents` and `AuditEvents` are insert-only; only the migrator connects as owner | The owner login | A bug or an injection cannot change the schema or rewrite evidence; `DatabaseSecurityTests` pins every grant |
| Read consistency | `READ_COMMITTED_SNAPSHOT` (as on Azure SQL); `MAXDOP` 1 | Locking reads | Locking reads deadlocked concurrent account changes; `SESSION_CONTEXT` can give wrong results in parallel plans |
| Sessions | Server-side sessions (`SqlTicketStore`, table `AuthSessions`); the cookie holds only a key | Self-contained cookie tickets | Sign-out, deactivation and factor changes end sessions at once |
| MFA | The default authorization policy, not a check per endpoint | Attribute per endpoint | A forgotten attribute cannot open an endpoint |
| Clocking idempotency | `Idempotency-Key` per clock action; the answer commits with the writes (`StageCompletion`) and replays byte for byte; the same key on the other action gets 422 | Unique constraints only | Retries over flaky mobile networks give exactly one shift and the same answer |
| Concurrency on edits | `ETag` from row versions, and `If-Match` on every edit of company settings, teams and employees (428 without, 412 when stale). Two edits that span both databases, a team's managers and an employee's name and team, answer 200 with an old version when the requested state is already in place (RFC 9110 allows it). An employee edit checks the team against the employee row and the name against the account stamp. Deactivation, reactivation and the two resets are actions that take no `If-Match`: the first two can be repeated safely, and a repeated reset replaces what the first one issued | Last writer wins | Two admins cannot silently overwrite each other, and a retry after a lost answer across the two databases does not get a false 412 |
| Cross-database writes | Account changes in one company run under the SQL application lock `company-accounts:{id}`. Writes are ordered so that a partial failure is visible and repeating the request finishes it. The Manager role is recomputed for the whole company from the team links on every managers request | A distributed transaction | The two contexts cannot share a transaction. Idempotent, self-repairing steps are simpler and observable |
| Retry strategy | `AttendanceExecutionStrategy`: EF's transient errors, plus severity 20 and above, plus SqlClient's lost-connection `InvalidOperationException`s matched by message. `OnRetry` drops a leftover transaction and closes the connection | EF's default list | Linux reports a closed connection as severity 20, and a killed pooled connection can surface as an `InvalidOperationException`. Builds ship English resources only, so the message match does not depend on the server's language |
| Front door | A YARP gateway project (the only published endpoint); the API is internal | The Aspire YARP container | Rate-limiter policies need code. The gateway limits per client address, requests in flight, body size and time; the API keeps the per-user, per-company and sign-in limits, because only it can read the session |
| Forwarded headers | Trusted only from configured networks (loopback in Development); required outside Development | Aspire's trust-everyone switch | A client cannot forge its address to escape the per-address limits |
| Metrics | Pushed over OTLP to Prometheus's receiver; Grafana provisioned from files; local only | Scraping `/metrics` | Reaches the worker, which has no HTTP endpoint; no prerelease exporter package |
| JSON | `System.Text.Json` source generation (`ApiJsonContext`) for every business request and response | Reflection | No reflection per request; the document shows required fields exactly |
| API contract | `docs/openapi/v1.json` is the published contract; `OpenApiTests` (in `Attendance.Api.Tests`, through `WebApplicationFactory`) fails on drift, and the web app's `contract:check` fails when the generated client differs from it | A generated document only | The web app's client is generated from a reviewed file, and the contract can be regenerated without Docker |
| Cross-company 404 | Another company's id answers 404 like a missing one, wherever it sits. `CrossCompanyTests` reads the contract and fails when a uuid has no cross-company attempt; each attempt first succeeds with the company's own ids | Tests written per endpoint by hand | A new endpoint cannot ship without isolation coverage |
| Ids | Strongly typed ids with EF value converters and default type mappings | Raw `Guid`s | An employee id cannot be passed where a team id is expected |
| Time handling | NodaTime for work dates and DST; clock times stored as `datetimeoffset(7)` with the provider's offset; durations stored as 100 ns ticks (end minus start) and reported as whole seconds, truncated | `DateTime` with local time | The repeated autumn hour and the skipped spring hour stay unambiguous |
| Account resets | A password reset removes what signs in on its own: the password becomes a random hash nobody knows, passkeys are deleted, any lockout is cleared, earlier codes are revoked and a new one is issued. An authenticator reset deletes the authenticator key, recovery codes, a pending enrolment and every passkey. Both need an active employee, rotate the security stamp and delete every session under the company lock | Keeping the old password until the new code is used; clearing the password hash; keeping passkeys on a password reset; an authenticator reset that also replaces the password | A reset after a leak locks every standalone credential out at once. A random hash keeps "set a password once" visible, so a reset employee is not mistaken for a new one, and a wrong password costs the same hashing as for any account. With passkeys gone, doing both resets in either order leaves the new code as the only way in. The two stay separate, as planned: someone who lost a phone keeps their password |
| Demo accounts | The migrations job creates Demo AG, its team and four accounts, and on every run repairs only what drifted from the README: company status and settings, account state, password, lockout, authenticator, team and managers. Extra passkeys and recovery codes are removed. The demo operator is a separate account, `demo@platform`. Switching off first deactivates the four accounts, then suspends Demo AG and every company the platform audit records as created by the demo operator, again on every run while the demo is off. A failed repair is logged and does not fail the migrations run; a failed switch-off does | Giving the real operator the demo credentials; creating the accounts once only; deleting them on switch-off; tracking and undoing everything visitors created | The real operator never carries public credentials. A public demo is repaired by re-running the job, and deactivation keeps the audit trail. A run with nothing to repair writes nothing. Suspending a company locks out everyone in it, so switching off reaches the companies visitors created through the demo operator. Admins the demo operator invited into other companies stay out of reach, so the demo never runs where real companies live, and real customers start on a fresh database |
| CSV import | A required header row. The whole file is validated first, with batch lookups, and rejected whole on any problem. Then each row goes through the one add-employee flow. Rows already added are left alone | One transaction for the whole file; adding valid rows and skipping bad ones | Accounts and employees live in two databases, so one transaction is impossible. Reusing the add flow keeps one set of rules. Rejecting whole matches the owner's decision on unknown teams. Repeating a file is safe |
| Audit | Company audit events commit with their change. Audits written after a commit that cannot share its transaction use no cancellation token | Writing audits on a best-effort basis | A disconnecting client cannot skip an audit |
| Shift versions | `Shift.Revision`, raised by every change in the domain, is the version in answers, ETags and `If-Match` | The row version, as for teams and employees | A correction's answer is stored before the commit, so its version must be known then; a replay carries the right one |
| Manual and corrected shifts | Shorter than 24 hours; no time later than the server clock plus the 2-minute tolerance | No upper bound; asking the trusted time sources for "now" | A day-long typo would inflate payroll silently; the future check is a sanity bound, not an attendance time, and a time-source call would add a failure path to every correction |
| Corrections | One transaction under an application lock per employee: version, overlap, change, `ShiftCorrections` row, audit and stored answer | The unique index alone | Overlaps span rows, so only a lock serialises them; no month lock is planned, since the Phase 6 lock is a dummy |
| A manager's reach | Outside a manager's teams and own shifts, 404 `not-found`; their own shifts only while they manage a team | 403 | Answers as for any id the caller cannot see; a role left over without team links reaches nothing |
| Void | A reason, an `Idempotency-Key` and `If-Match`, like a correction | No `If-Match` | A void from a stale copy would discard a colleague's correction for good, since a voided shift cannot change again |
| Flagged shifts in the overlap check | A flagged shift counts only at its start until its end is known | Reaching to infinity, like an open shift | A shift flagged at the next clock-in (FR-12) always has a later shift, so an open-ended flagged shift would block every later fix for that person. The cost: a shift added inside the flagged hours blocks setting the flagged end later, until one of them is voided |
| 5d split | 5d-1 corrections and history, 5d-2 presence and team shifts | One pull request | Smaller reviews |
| Shift lists | Keyset paging on (start, id) with an opaque cursor; at most 31 days and 100 rows a page | Offset paging | Stable while shifts are added; manual shifts often share a start |
| Presence | Open shifts only, oldest first | Including flagged shifts | A flagged shift means the person forgot to clock out, not that they are in |
| Team filter | The employee's current team | The team at the time of the shift | Teams keep no history yet |
| Audit query | Company admins only; whole days in the company's zone (at most 31), newest first, keyset on (time, id); whole-value actor and action filters, ignoring case (the database's default collation) and trailing spaces (SQL Server's `=`) | Oldest first, like the shift list; prefix or free-text search | Admins look for what happened last; whole-value filters run on top of the (company, time) index |
| Worker login | `attendance_worker` in `attendance_jobs`: SELECT on Tenants and Shifts, on Employees only company, id and status, and on IdempotencyKeys only company and expiry; DELETE on IdempotencyKeys; EXECUTE on the two job procedures; no direct UPDATE or INSERT | Reusing the API's login; UPDATE on `Shifts([Status], [Revision])`, as the plan had it | A worker bug or a leaked worker password can do nothing the sweep would not do: it cannot set times, void or restore shifts, flag a shift that is not due, write audit data of its own, or read personnel numbers, sessions or stored answers |
| Job procedures | `security.CompaniesForJobs` (every company's id, suspended ones included, in id order) and `security.FlagMissingClockOut` (decides the rule on the database's clock, flags, and writes the audit row with data built in SQL, in one transaction), both `EXECUTE AS OWNER` | Exempting the worker from row-level security; table grants for the flag; a flag procedure that trusts the caller's decision or data | The only cross-company read is the id list, and the only write on shifts is a flag the rule allows |
| Job locks | A Redis key per job with a random token (`SET NX PX`, released by compare-and-delete), in the worker only; the run stops 30 s before the lock expires; the outcomes tell a held lock (`lock-held`) from Redis being down (`lock-unavailable`) | SQL application locks; no lock at all | D12 keeps locks in Redis; stopping early keeps runs from overlapping; a lost lock is harmless because both jobs are idempotent; an alert can tell an outage from replicas taking turns |
| Sweep grace | The company limit plus the 2-minute clock tolerance, measured on the database's clock | The limit alone; the worker's clock; the trusted clock's skew bound | A flagged shift refuses every clock-out, so the sweep waits until a clock-out stamped within the limit has long committed; the database's clock is one synced clock for every replica, and two agreeing providers may override the server clock, so no skew bound holds |
| Companies in a job run | One at a time; each run starts where the worker process's last run stopped; a failing company is logged and the others go on | Stopping at the first failure; starting at the first company every time; keeping the position in Redis | A slow or failing company, or a budget cut, cannot keep later companies from being swept; after a restart a worker starts from the first company |
| Job metrics | Counters start at 0 for every job, outcome and reason; only the sweep's flags are counted | Counting every flag source | Dashboards show 0, not "no data"; counting clock-in and deactivation flags exactly would need hooks in their retry paths |
| Payroll samples | `/api/v1/months` endpoints in the API layer with no handler, no table and no audit row. Every month reads `Open`; a lock answers `Locked` and stores nothing; a reopen checks its reason like a correction; the export is a fixed table of two made-up people on the first three weekdays of the month, as CSV (UTF-8 with a byte-order mark, CRLF, RFC 4180 quoting) or XLSX (Open XML SDK 3.5.1) | Handlers and a `MonthLocks` table, as planned before 2026-12-02; static sample files | Nothing happens, so there is nothing to handle, store or audit; the front end still gets the real paths and answer shapes; the SDK is the specification's choice; its validator checks a generated workbook in the unit tests, and the reviewer opened one in desktop Excel without a repair prompt |
| One person's data export | One JSON file built in memory and sent whole. It holds the employee, the account without any secret, every shift as the shift history shows it to the employee, and the audit events about the person, with actors as `self`, a name or the system. What the person did to others keeps only the time and the action. The export is audited after every read and before the answer, and the person's entities go to SQL as one JSON parameter | Streaming the file; a ZIP of CSV files (the owner chose JSON); leaving the audit log out | An access request needs a complete file or none. The employee already sees the shift history in the app, so the export shows nothing new about colleagues, and GDPR Art. 15(4) keeps other people's data out. One JSON parameter gives the database one query shape whatever the count |
| Code style | No comments; analyzers (Meziantou and .NET) as errors; warnings as errors | Comments and warnings | Names carry the intent, and quality gates are enforced by the build |
| Web tooling | oxlint with type-aware rules (`oxlint-tsgolint`) and a local no-comments plugin; Prettier; openapi-typescript in a `contract/` npm workspace with TypeScript 5.9 | ESLint with typescript-eslint; TypeScript 6 | TypeScript 7 has no JavaScript compiler API, so typescript-eslint and openapi-typescript cannot run on it; Vite's own TypeScript 7 template makes the same choice |
| Serving the app | The Vite build in the API's `wwwroot`, served from the same origin; static files before authentication, `/assets` immutable, client routes answered with `index.html` | A separate static host or CDN; an MSBuild step that runs npm | One origin keeps cookies, antiforgery and passkeys simple; .NET builds need no Node, and CI builds the app first |
| Content Security Policy | Self-only, with a fresh nonce per page for Emotion's styles; fonts and images as files, never `data:`; Zod `jitless` | `'unsafe-inline'` styles; `data:` fonts | The strictest policy MUI allows; the browser tests catch any library that breaks it |
| Client state | TanStack Query for server data, the session as one query; reset on every change of identity, and a full reload on sign-out | A global store | Nothing from a previous person stays in memory |
| Languages | German (Switzerland) and English; the browser decides first, other languages get German; the choice is kept per browser | Following the account | Works before sign-in; one setting less on the server |
| Bundles | React, MUI and the other libraries in three chunks beside the app's own code | One bundle | Each chunk stays under 500 kB, and the libraries stay cached when only the app changes |
| Installable app | A web manifest and icons; no service worker | A service worker with offline caching | Offline clocking is excluded, and a cache could show a stale status |
| Browser tests | Playwright for .NET inside `Attendance.EndToEnd.Tests`, sharing the one AppHost start, its fake time sources and seed helpers | Playwright for Node in a second test runner | One start of the system, one language for the end-to-end tests |
| Operator's company list | `GET /api/v1/platform/tenants` reads the owner-run procedure `security.CompanyDirectory`, granted to `attendance_app` only | Letting the API login read every row of `Tenants` | Operators have no company; the API login still sees only its own company directly, the same pattern as the worker's `CompaniesForJobs` |
| Authenticator QR code | Drawn in the browser as SVG from `authenticatorUri` with `uqr` (MIT, no dependencies) | An image from the server or a QR service | The key never leaves the page, and the CSP needs no image source |
| Re-authentication | One provider: a `reauthentication-required` answer opens a dialog that signs in again with the name fixed (password and second step, or a passkey), then retries the request once; requests while it is open share it. Someone whose only second step is a passkey is offered only the passkey. If the sign-in brings back another person, or the person cannot be read, the app reloads | Sending the person to the sign-in page | The change goes through without losing the page; someone else's passkey on a shared device cannot act on the first person's page |
| Codes shown once | Activation and recovery codes live only in the dialog or page that shows them, never in the query cache or browser storage; copy and print, and print shows only the codes | A file to download | As planned; nothing keeps them after the dialog closes |
| Clock keys in the browser | One `Idempotency-Key` per tap, kept per person and action outside React until a final answer. Kept after anything not final (no answer, 500, 502, 504, a busy 409 after one retry, 429, 503) until a status read shows the action took effect, or for 10 minutes; dropped by anything final and by a tap on the other action | A new key per request; keys kept until any answer; storage across reloads | A lost answer or a double tap records once (FR-08), and an old stored answer can never come back as a fresh success; a key never passes to another person on a shared device |
| Query retries | One retry for network failures, 5xx, 408 and 429; none for other 4xx | TanStack's default of three for everything | A refusal such as "not an employee" shows at once instead of after a wait |
| Landing page | Anyone with the Employee role lands on the clock; the overview stays for admins without an employee record until Phase 7d | The overview for everyone | Clocking is what employees open the app for |
| Second steps in browser tests | Authenticator codes from `BrowserClient.UnusedCodeAsync`, which hands out each 30-second step once per account; passkeys through Chromium's virtual authenticator | Retrying refused codes; the software passkey of the API tests | The server refuses a step it has seen, and tests share the operator; the virtual authenticator runs the browser's own WebAuthn calls |

## 4. Edge cases and how they are handled

| Case | Handling | Covered by |
| --- | --- | --- |
| Clock-in in the skipped spring hour or the repeated autumn hour | Times come from the provider with their offset; work dates use NodaTime; a manual time in the repeated hour must state CET or CEST, one in the skipped hour is rejected | Domain DST tests for 2026 and 2027; end-to-end DST round trips |
| A provider that is slow, wrong, cached or disagrees with the server clock | Zone, IANA offset, local-against-UTC, no-cache and 2-minute checks; 1.5 s timeout with no retry (the next provider is the retry); provider health rests a failing provider | `TrustedClock` tests; end-to-end slow or wrong provider |
| Both providers down | 503 with `Retry-After`, nothing recorded, the attempt audited; the same key works again | End-to-end |
| Redis down or slow | Each job run is skipped as `lock-unavailable`, logged and counted; clocking does not notice | `JobTests`, `ClockingWorksWhileRedisIsStopped` |
| Audit days near the calendar's ends | 400 for days before 2000-01-01 or after 2999-12-31, which cannot all become instants in every zone | Unit and end-to-end |
| Double submit or parallel clock-ins | Idempotency key with replay; a unique index allows one open shift per employee | End-to-end retries and parallel keys |
| Forgotten clock-out | Flagged at the next clock-in, when a clock-out comes past the limit, or by the worker's sweep, which runs every 5 minutes and flags shifts past the limit plus 2 minutes; never closed with an invented time | End-to-end missing clock-out limit and `JobTests` |
| Another company's ids in a path, query or body | 404, indistinguishable from a missing id | `CrossCompanyTests` over every id in the contract |
| A client forging `X-Forwarded-For` | Forwarded headers accepted only from configured networks | Gateway tests (`TrustedForwardingTests`, `GatewayTests`) |
| An office behind one address at shift change | Per-address token bucket of 600, refilling 10 a second, configurable; tuned by the Phase 8 load test | Gateway tests |
| A partial failure across the two databases (manager roles, employee edits, deactivation) | Each step is idempotent; repeating the request finishes it; roles are recomputed company-wide; the employee answer shows `accountActive` | Unit tests; end-to-end managers and deactivation |
| A killed or failed-over pooled connection | The connection is closed and the work retried on a fresh one with the company set again | `KilledPooledSessionComesBackWithTheSameCompany`; strategy and interceptor unit tests |
| A client disconnecting mid-request | Clocking ignores disconnects once a time is stamped; transactions commit without the request token; post-commit audits ignore cancellation | Code review and design |
| A promoted manager without a second factor | The next security-stamp check turns on `mfa_required`; they must enrol before clocking | End-to-end |
| A deactivated employee | Sessions deleted at once, sign-in refused, clocking refused, open shift flagged, manager links and role removed | End-to-end |
| A sign-in or clock-in racing a deactivation | The session ends at the next security-stamp check (1 minute); a racing clock-in can open a shift, which the sweep flags at its next run (`employee-inactive`) | `JobTests` |
| A forgotten password or a lost activation code | The admin issues a new code: earlier codes stop working, the old password, the passkeys and any lockout go, every session ends; the authenticator stays | End-to-end |
| A lost phone or passkey | The admin resets the second factor: the authenticator, recovery codes, a pending enrolment and passkeys are deleted and every session ends; the person signs in with the password and enrols again | End-to-end, for a manager |
| Password and phone both in someone else's hands | Reset the password, then the second factor. In the other order the other person can sign in between the two and set up an authenticator, so the second-factor reset is repeated; either order ends with the new code as the only way in | Documented guidance; Phase 7 offers the order in the admin screens |
| A sign-in waiting for its second step when a reset lands | Both resets rotate the security stamp, and ASP.NET Core 11 checks it in the two-step cookie, so the second step fails | End-to-end, for the password reset |
| A sign-in racing a reset leaves a session with the old stamp | It ends at the next stamp check (1 minute), and cannot add or change a factor before then, since every factor change checks the stamp | End-to-end, with the stamp changed in SQL |
| A reset of a deactivated employee | 409 `employee-inactive`; reactivate first | Unit and end-to-end |
| A visitor breaks the demo (resets, deactivation, managers, settings, lockout, a suspended company, an added passkey or recovery codes) | The next migrations run repairs what the README promises and leaves everything else | End-to-end |
| Two people use the same demo account at once | Each authenticator code works once; the README asks for one person per account | Documented |
| The same CSV file imported twice | Rows already added are `Unchanged`, with no new code, so codes already handed out stay valid | Unit and end-to-end |
| A CSV row races another admin between the check and the add | The row is reported as `Failed` with its problem code; the other rows go on | Unit |
| Two runs of the same CSV file at once | The later run can reissue codes for rows the earlier one has just added; its own answer holds the codes that work | Documented |
| A CSV header in another language | Refused as `header`, because the header row is required; without that rule its first row would be imported as an employee | Unit |
| A CSV row with data only past its fifth field | Kept and reported as `row: columns`, not skipped as blank | Unit |
| A name or personnel number with a line break or a direction override | Refused in employee and admin display names and team and company names (`PlainText`), and by the narrower personnel-number rule; passkey names, which only their owner sees, are only trimmed | Unit |
| Two personnel numbers that look alike, through a letter from another alphabet, a long dash, a space or an invisible character | Refused as `invalid`: personnel numbers allow only A-Z, a-z, 0-9 and - _ . / (owner decision 2026-12-02); a check constraint holds the same rule for direct writers | Unit and end-to-end |
| A personnel number made only of marks, such as `-` | Refused as `invalid`: a number needs at least one letter or digit | Unit and end-to-end |
| A manual shift submitted twice | The second answer replays the first; another body with the same key gets 422 | Unit and end-to-end |
| A correction from a stale copy | 412 `stale-version`; without `If-Match`, 428 | Unit and end-to-end |
| A manual shift overlapping another shift | 409 `shift-overlaps`; an open shift reaches to infinity, a flagged shift counts only at its start, and touching ends do not overlap | Unit and end-to-end |
| A commit whose acknowledgement is lost | The execution strategy's retry finds the answer already completed under its claim and replays it, instead of refusing its own change | Unit (a retried attempt) and end-to-end (the store answers only the claim that completed) |
| A manual time in the skipped or repeated hour | 400 `time-skipped`, or `offset-required` listing both offsets | Unit; end to end for 2026 and for the 2027 refusals, while the accepted 2027 cases are still in the future |
| An open shift voided by mistake | Voided, so the employee can clock in again; the history keeps the punch | Unit and end-to-end |
| Many shifts starting at the same instant | Paging orders by start and id, so a page boundary never skips or repeats one | End-to-end |
| The answer to an import is lost | The added employees stay pending; importing again reports them `Unchanged`, and the admin issues their codes with the password reset | Documented |
| Concurrent edits by two admins | `If-Match` with versions; 412 for a real conflict | End-to-end |
| A clock-in while an export runs | The export may miss it. Clock events of a shift it did not read are left out, so nothing points at a missing shift | Unit |
| A deactivated employee asks for their data | Exported like an active one | End-to-end |
| Thousands of shifts in one export | The entities travel as one JSON parameter, so the query keeps one shape | End-to-end (2,500 shifts); the SQL shape is pinned in a unit test |
| A sign-in link whose return path points elsewhere | Only a path on the app's own origin is kept, checked after dot segments are resolved (`/.//elsewhere` included), and never the sign-in page; anything else returns to the start page | Vitest |
| The antiforgery token after a change of identity | It belongs to the signed-in person, so it is dropped after a sign-in step, sign-out and any 401, and fetched again; a write refused as `antiforgery-invalid` is retried once with a new token | Vitest |
| A library that needs `eval` or inline styles | Zod runs `jitless`, Emotion's styles carry the page's nonce, and assets are files | Browser tests record every CSP violation |
| An office behind one public address loads the app | Reading `/assets/` (GET, HEAD) does not spend the gateway's per-address token bucket; API calls do, and every request, assets included, counts against the requests in flight per address. A missing asset is answered before authentication, so it costs no session lookup | Gateway tests, API tests |
| The page template asked for by another spelling (`//index.html`) | Static files serve no HTML, so the page only comes from the shell, with its policy and a fresh nonce | API tests, browser tests |
| Signing out fails (no connection, 503) | The person is told and stays on the page; only a completed sign-out reloads to the sign-in page | Vitest |
| A clock-out whose answer never arrives (the network drops it) | The key stays; the next tap sends the same key and gets the stored answer, so one shift records once | Vitest, browser tests |
| Both time services down at a tap | Nothing is recorded, the refusal is audited, the button counts down `Retry-After`, and the same tap then succeeds | Vitest, browser tests |
| A timesheet address with a bad period or date (`?date=2026-13-01`, or a year outside 2000 to 2999) | Falls back to this week, in the company's zone | Vitest |
| A clock key kept from a lost answer while the state has moved on (the next day's clock-in) | Dropped once a status read shows the action took effect or the key is over 10 minutes old, and by a tap on the other action, so the server cannot replay an old answer as a fresh success; a request still being processed keeps its key, so a retry replays its answer | Vitest |
| Two moments shown in the hour that repeats when the clocks go back | Each carries its offset (`02:30 GMT+2`, `02:30 GMT+1`) | Vitest |
| Someone else's passkey in the confirmation dialog (a shared device), or a session that cannot be read afterwards | Treated as another person: the app reloads and nothing is retried | Vitest |
| Someone whose only second step is a passkey confirms a change | Their password sign-in has no second step, so the dialog offers only the passkey; a password would leave the change refused again | Vitest, browser tests |
| Two changes ask to confirm at once, or a sign-in answers after its dialog was closed | They share one dialog; an answer for a closed dialog is ignored | Vitest |
| Setting up the authenticator app takes past the 10 minutes after sign-in | "Turn on" asks to confirm the sign-in, then sends the same code; the key already scanned stays valid | Vitest |
| The browser refuses a passkey: the device already holds one of the person's, or another reason | Its own message, never "the server cannot be reached" | Vitest |
| A new passkey's name after others were removed | The first number no passkey of the person uses | Vitest |
| A second step refused or past its 5 minutes | The step says the code is wrong or too old and offers to start again; wrong codes count towards the lockout like passwords | Vitest |
| A session that still has to set up a second step | Every page but the set-up page sends it there; the set-up page sends anyone who needs no further step home, and someone who already has an authenticator app back to the account page | Vitest |

## 5. Deliberately excluded

- **Out of v1 by the specification:**
  - payroll calculation;
  - break tracking (D7);
  - email sending;
  - shift schedules, absences and leave, working-time-law warnings (D10);
  - native mobile apps (an installable web app instead, D6);
  - billing and self-service sign-up (the operator creates companies);
  - location tracking.
- **Offline clocking:** a device clock may never be the source of a clock time.
- **Automatic clock-out at a fixed time (D8):** an invented end time would be a fabricated record.
- **Accepting the server time when no provider answers (D2).**
- **Redis on the clocking path (D12):** clocking relies on SQL guarantees.
- **External identity providers for v1 (D5):** company SSO can come later.
- **A database per company (D3).**
- **Third-party mediator libraries (D11).**
- **Production monitoring stack for now:** Prometheus and Grafana run locally only; production monitoring is decided in Phase 9.
- **A real month lock and payroll export (2026-12-02):** the endpoints answer with samples instead.
- **The retention purge (2026-12-02).**
- **Exporting and deleting a company's data at contract end (2026-12-02).**

## 6. Known limitations

| Limitation | Status |
| --- | --- |
| The provided Redis Cloud instance does not accept TLS, so its password can be read on the path | Owner to enable TLS and rotate the password before go-live; Redis holds only lock keys, no personal data |
| The data protection key ring is in the same database, so a database copy is enough to forge sessions | Phase 9: Key Vault wraps the key ring, then authenticator keys are stored protected |
| Rate limits and the 60 s settings cache count per API replica | N replicas allow N times the limits; the Phase 8 load test tunes them |
| time.foo allows 120 calls a minute per address, so the shift-change peak of 200 clock actions a second needs shared readings | Phase 8 |
| Role and MFA changes and a company suspension reach an open session within 1 minute (the security-stamp interval). A deactivation or a reset deletes sessions at once; only a sign-in racing it lasts until that check | By design; documented in the threat model |
| Clock-in does not check overlaps with manual shifts | A manual shift or a corrected end may lie up to 2 minutes ahead (the clock tolerance); a clock-in inside that window overlaps it |
| A team's shift list and presence follow today's membership | Teams keep no history |
| The shift list has no index on (company, start) | Phase 8 load test |
| Presence returns every open shift in reach in one answer | Bounded by the company's size; a page limit if a customer needs one |
| Platform audit events (operator actions, operators' sign-ins) have no read endpoint | A platform view if operators need one |
| The dashboard counts only the sweep's flags; flags at a clock action or a deactivation are in the audit log only | A counter in those handlers if the dashboard needs them |
| The sweep can flag a shift that a valid clock-out could still close: if that clock-out spends more than 2 minutes between reading its trusted time and committing, or if both time providers agree on a time more than 2 minutes behind the database's clock | Accepted: commits take milliseconds and the providers keep accurate time; the clock-out is then refused as past the limit, and an admin can correct the shift |
| A post-commit audit can still be lost if the process crashes right after the commit | Accepted; documented |
| An employee's version changes on some sign-ins (failed attempts, TOTP steps), which can cause an occasional 412 for an admin editing at that moment | Accepted; the admin re-reads |
| After an authenticator reset, whoever knows the person's password can enrol a new authenticator | The admin checks who is asking, and resets the password first when in doubt; documented in the threat model |
| While `demo-accounts` is on, anyone with the README can sign in, also as a platform operator who can list every company, create companies and invite admins; switching off suspends the companies it created, but not admins it invited elsewhere | Owner decision for the demo; real customers start on a fresh database with the demo off |
| SqlClient lost-connection errors are matched by their English text | Builds ship English resources only; to recheck on SqlClient upgrades |
| Prometheus and Grafana are local only; Azure Monitor and alerts are not set up | Phases 8 and 9 |
| Since partway through Phase 5b, end-to-end tests run in CI only; the full local `aspire run` walkthrough is pending | After Phase 5, when the machine has memory free; the docs came first (owner, 2026-12-02) |
| Breaks of 30 min or more are not recorded (D7) | The customer documents them another way (open with the owner) |
| The web app covers sign-in with every second step, activation, enrolment, the account page, the operator's companies and the employee's clock, timesheet and shift history; the manager and admin screens are still API only | Phases 7c-2 and 7d |
| The operator's company list has no paging | Enough for tens of companies; paging when the platform grows |
| The app's scripts are about 260 kB compressed on the first visit | Cached as immutable afterwards; the role screens can load on demand if it grows |
| Reading `/assets/` is limited per address only by the requests in flight, so one address can download the scripts in a loop | Phase 8 load test: a CDN or a separate, generous per-address allowance |
| time.now's general terms speak of personal, non-commercial use, while its developer page offers the API for commercial projects, asking for a link back (on the About page) | Open with the owner before go-live |
| Records are never purged: clock events, corrections and audit entries stay past the retention period, and `RetentionYears` has no effect | Owner decision 2026-12-02; the records stay at least the five years Swiss law asks for |
| A departing company's data is removed only by hand in the database | Owner decision 2026-12-02 |
| The payroll endpoints answer with samples: a lock is not kept, and the export holds no real data | Owner decision 2026-12-02; the front end can still be built against them |
| The data export leaves out admins (they have no employee record) and past manager assignments (only current ones), and it is not one consistent snapshot | Accepted in the Phase 6 plan (2026-12-02) |
| The data export's audit read scans all of the company's audit rows, so a very large company with decades of records could pass the 30-second limit | Two indexes, on company and entity and on company and actor, in one migration if a customer needs them |
