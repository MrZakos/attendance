# CLAUDE.md -- Attendance

Multi-tenant employee attendance system for Swiss companies; the first customer is in Zurich.

## Source of truth

- Specification: https://claude.ai/artifact/2Bn8VRswC8dcU11gqaxbWB. It is a Claude Doc: read it through the Claude Docs connector before changing behaviour, because the owner may have edited it.
- Summary page: https://claude.ai/artifact/CeLc34fqBNeBV499VAE8mo.
- Decisions D1-D12 and the decision log are in section 9 of the specification.
- [`DECISIONS.md`](DECISIONS.md) summarises the decisions, alternatives, edge cases, exclusions and limitations; update it with each decision. [`docs/claude-code.md`](docs/claude-code.md) records how Claude Code is used, and [`.claude/plans/`](.claude/plans/) keeps every approved plan: add each new phase plan there.

## Rules

- Plan first. One phase per pull request (specification section 7); merge after CI is green.
- No comments in code; names carry the intent.
- Clock-in and clock-out times come only from the external time sources (section 3), never from the browser or the server clock.
- Correctness lives in SQL Server: constraints, row versions, row-level security. Redis holds only scheduled-job locks and is never on the clocking path (`ClockingWorksWhileRedisIsStopped`).
- Secrets live only in user secrets locally and in deployment secrets in production: never in the repository, the specification, logs or commits. The production Redis connection string is one of them.
- Package versions live in `Directory.Packages.props`. Check a version on NuGet before adding it. No packages with commercial licences (MediatR 13 and later, FluentAssertions 8 and later).
- npm packages in `web/attendance-web` are exact versions: the newest release at least 14 days old on the day it is added, checked on the registry; `package-lock.json` is committed and CI installs with `npm ci`.
- Verify before claiming: `dotnet build -c Release` with 0 warnings, then `dotnet test -c Release`. For the web app, in `web/attendance-web` with the Node of `.nvmrc`: `npm run format:check`, `npm run lint`, `npm run typecheck`, `npm test`, `npm run contract:check` and `npm run build`.

## Known constraints

- Aspire 17: the AppHost build needs the Aspire CLI at the same version as `Aspire.Hosting.AppHost`. CI installs it with `.github/actions/install-aspire-cli`.
- Asp.Versioning.OpenApi 10.2.3 needs Microsoft.OpenApi 2.x, while Microsoft.AspNetCore.OpenApi 11 needs 3.11 or later. The API therefore uses Asp.Versioning.Mvc.ApiExplorer with the built-in OpenAPI document, and the analyzer rules AV0029 and AV0030 are off for the API until a compatible Asp.Versioning.OpenApi ships.
- The provided production Redis (Redis Cloud, Azure East US) does not accept TLS on its port (checked 2026-11-30).
- Local launch profiles use http, so the end-to-end tests and CI need no developer certificate.
- Microsoft.Data.SqlClient refuses invariant globalization (`NotSupportedException`), so globalization stays on in every project; container images need ICU.
- On .NET 11 some packages come with the platform, and an explicit reference fails the build (NU1510): `Microsoft.Extensions.Logging.Abstractions` everywhere, and `System.Formats.Cbor` in any project with the ASP.NET Core framework reference.
- `RemoveAllResilienceHandlers` is experimental (EXTEXP0001); the warning is off for `TimeSourceRegistration.cs` only, because the time-source clients must not carry the default resilience handler's retries.
- In Aspire 17, `EndpointProperty.Host` of the SQL Server container resolves to `host.docker.internal` when a project reads it, and the proxy does not listen there. The API's connection string uses `EndpointProperty.IPV4Host`, as Aspire's own SQL connection string does.
- EF Core 11 names migration classes with their timestamp (`_20261130210213_InitialSchema`). Do not pass `--namespace` to `dotnet ef migrations add`: it moves the model snapshot into a stray folder.
- The SQL Server container is 2022 (`2022-latest`), so the model pins compatibility level 160 (`AttendanceSqlServer`) and never uses the SQL Server 2025 `json` type.
- On Linux, SqlClient reports a connection the server closed as error 0 with severity 20, which EF Core's transient list leaves out (Windows reports 10054). `AttendanceExecutionStrategy` therefore also retries severity 20 and above.
- A dead connection can also surface as an `InvalidOperationException` from SqlClient: "requires an open and available Connection" or "The connection is closed". SqlClient's rethrow loses the exception's `Source`, so `AttendanceExecutionStrategy.IsLostConnection` matches the English message. `OnRetry` drops a transaction left by the failed attempt (a retrying strategy refuses transactions started outside it) and closes the context's connection, so the retry starts on a fresh pooled connection. Work nested in another context's strategy (the attendance links inside the accounts lock) recovers through the interceptor's close and the message match instead. Builds keep English resources only (`SatelliteResourceLanguages` in `Directory.Build.props`), because SqlClient ships translated messages, German among them.
- `TenantSessionContextInterceptor` closes the connection when setting the company fails. EF leaves a connection open when a connection-opened interceptor throws. Its next use would skip the interceptor and run without the company, where row-level security would quietly show nothing (the cause of the `KilledPooledSessionComesBackWithTheSameCompany` flake).
- Identity's schema version 3 (with the passkeys table) comes from `IdentityOptions` in the context's application service provider. `AccountsDesignTimeDbContextFactory` supplies it; without it, `migrations add` silently drops `AspNetUserPasskeys`.
- `UserStoreBase.RedeemCodeAsync` hands the remaining stored codes back through the virtual `ReplaceCodesAsync`. A store that hashes recovery codes must therefore override `RedeemCodeAsync` whole, as `AttendanceUserStore` does.
- `PerformPasskeyAssertionAsync` and `PerformPasskeyAttestationAsync` throw `InvalidOperationException` when no challenge is stored. `AttendanceSignInManager` treats that as a failed attempt.
- gitleaks in CI scans every commit of the branch and flags `password = "<literal>"` (rule `generic-api-key`). Keep deliberately weak test passwords in constants with neutral names. A flagged commit must leave the branch (amend it); a later fix commit is not enough.
- The cookie handler reuses the session key a request already carries when it signs in (aspnetcore issue 22135). `SessionStarter` therefore signs that session out and signs in through a fresh handler, so every sign-in gets a new key.

## Database

- The API connects as `attendance_api`, a member of the role `attendance_app`, never as `sa`. Only `src/Attendance.MigrationService` connects as the owner: it applies the migrations, then creates or updates the API's and the worker's logins (`LoginBootstrapper`). Locally the passwords are the generated AppHost parameters `sql-api-password` and `sql-worker-password`; Aspire 17 persists it in `%USERPROFILE%\.aspire\secrets\<UserSecretsId>\Development.json`, not in `dotnet user-secrets`.
- Row-level security: the policy `security.TenantIsolation` filters and blocks (after insert, after update) every company table by `SESSION_CONTEXT(N'TenantId')`, and filters `Tenants` by its `Id`; only `dbo` is exempt. `TenantSessionContextInterceptor` sets the value, read-only, on every connection open. `AttendanceSqlServer` forces `ConnectRetryCount=0`, so SqlClient never reconnects behind the interceptor's back.
- A request without a company gets no context (it throws). Jobs list companies through `security.CompaniesForJobs` and then work per company through `TenantDbContextFactory.CreateFor(company)`; only the two company lists (the jobs' `CompaniesForJobs` and the operator's `CompanyDirectory`), the migrator and the health check use the empty company.
- Idempotency: a request that writes completes its claim with `StageCompletion`, so the completion commits in the same transaction as the writes; `CompleteWithoutChangesAsync` is only for outcomes that wrote nothing. A takeover happens inside one SQL statement and only for a stale claim of the same request or an expired key.
- A new company table needs: `TenantId` first in its key, `RequireTenant()`, grants through `GrantToAppRole`, and the policy's three predicates through `AddToTenantIsolation` in the same migration (`RemoveFromTenantIsolation` in `Down`, before the table is dropped). `DatabaseSecurityTests` fails otherwise: it pins every grant of the app role and lists the global tables.
- `ClockEvents` and `AuditEvents` are insert-only for the API. `MAXDOP` is 1, because SESSION_CONTEXT can give wrong results in parallel plans.
- Reads use row versions (`READ_COMMITTED_SNAPSHOT`), as Azure SQL does by default. Under the container's default locking reads, two account transactions validating user names deadlocked on each other's rows.
- Contexts come only from `TenantDbContextFactory` (pooled) or the scoped registration that uses it; never register `IDbContextFactory<AttendanceDbContext>`, because a pooled context would keep the previous company.
- Two contexts. `AttendanceDbContext` holds the company tables. `AccountsDbContext` holds the global sign-in tables: Identity, `ActivationCodes`, `AuthSessions`, `PlatformAuditEvents` and `DataProtectionKeys`. These have no row-level security, because sign-in happens before the company is known. Its history table is `__AccountsMigrationsHistory`, and the migrator applies it after the attendance context. Links between the two contexts live only in accounts migrations.
- In a `LIKE` character set, put a literal hyphen right after a range, as in `[^._/A-Za-z0-9-]`: SQL Server reads `/-]` as the range from `/` to `]`, which refused every hyphen in the first personnel-number constraint. Check a new pattern against LocalDB before CI.
- Migrations run through the migrator, which sends each statement on its own; a rendered `migrations script` has no `GO` between procedure and function definitions, so a scripted deployment (Phase 9) needs an EF bundle or added separators.
- New migration: `dotnet tool run dotnet-ef migrations add <Name> --context AttendanceDbContext --project src/Attendance.Infrastructure --startup-project src/Attendance.MigrationService --output-dir Persistence/Migrations`. For the accounts context, use `--context AccountsDbContext --output-dir Accounts/Migrations`. Migrations are generated code; put hand-written SQL in helpers such as `SecurityMigrations` and `AccountsMigrations`. A statement that cannot run in a transaction gets a migration of its own.
- `AspNetUsers` is the one global table with a `TenantId`. `DatabaseSecurityTests` allow-lists it with no predicate and exactly the planned grants. The company of an account never changes: EF leaves `TenantId` out of updates, and the app role is denied UPDATE on that column.
- Every employee row links to its account through `Employees.UserId`.
  - The foreign key `Employees(TenantId, UserId)` → `AspNetUsers(TenantId, Id)` lives in an accounts migration, so an employee always belongs to an account of its own company.
  - A test that inserts employees directly creates the account first, with `Companies.AccountAsync` or `Companies.HireAsync`.
- Work on a company outside a company request goes through the Application ports `ICompanyRegistry` and `IAuditLog`, which use `TenantDbContextFactory.CreateFor(company)`.
  - A company change and its company audit event commit in one `SaveChanges`; the platform audit event is written next.
  - An admin invitation commits with its platform audit event.
- Account changes inside one company serialise on the application lock `company-accounts:{id}` (`AccountLocks`). Admin invitations, activations and team manager changes take it; `IAccountDirectory.UnderCompanyLockAsync` runs other work under it.
- For Phase 9:
  - Azure Container Apps does not honour `WaitForCompletion`, so migrations run as a job there. The predicate exempts the migrator only if its identity maps to `dbo`.
  - Azure Container Apps' HTTP ingress ends a request after 240 s (Microsoft's ingress overview); premium ingress has an idle limit of 4 to 30 minutes instead. The gateway's time limits stay below it: 30 s, and 3 minutes for the employee import.
  - Forwarded headers: the gateway's `Ingress:TrustedNetworks` names the Container Apps ingress network, and the API's `Gateway:TrustedNetworks` names the gateway's. Both are required outside Development, and the services refuse to start without them. The gateway reads the client address and scheme from the ingress, then replaces the forwarded headers it sends on. Without this, `__Host-` cookies and antiforgery fail over the internal http hop, and every client shares one rate-limit partition. The AppHost turns off Aspire's own forwarded-headers switch (`DisableForwardedHeaders`), which would trust every caller.
  - Wrap the data protection key ring with Key Vault, then store authenticator keys protected. Until then, a database copy holds everything needed to forge a session.
  - Set `passkey-server-domain` to the production domain. The browser's Origin header must reach the API unchanged, because passkeys are checked against it.
  - Set a non-default `operator-sign-in-name`. Anyone who knows the name can keep the account locked out.

## Sign-in and sessions

- The sign-in name is `name@companycode`, for example `anna.meier@muster`. The company code `platform` is reserved for operators.
- Cookies are HttpOnly and SameSite=Strict everywhere.
  - Outside Development they use `__Host-` names and are always Secure.
  - In Development, over http, the names drop the prefix. `AuthCookiesTests` pins the production settings.
- Sessions live on the server (`SqlTicketStore`, table `AuthSessions`):
  - they end after 12 hours idle, or 7 days after sign-in at most;
  - sign-out deletes the row, so a copied cookie stops working at once;
  - every sign-in, and enrolling a first factor, starts a new session key and ends the one the browser carried;
  - a renewal for a different user or sign-in time deletes the row instead.
- MFA is the default authorization policy, not a check per endpoint. `mfa_required` is set for Manager, CompanyAdmin and Operator, and for Employee when the company rule is on.
  - A password-only session of such a user may only enrol a first factor, within 10 minutes of signing in.
  - Replacing the authenticator or renewing recovery codes needs `amr=mfa` and a sign-in within the last 10 minutes.
  - Every factor change (an authenticator, recovery codes, a passkey added or removed) also needs the session's security stamp to be current. `FreshSignIn` holds both rules: `AllowsEnrolmentAsync` and `AllowsAsync`. A session that a racing sign-in left behind after a reset cannot add a factor in the minute before the stamp check ends it.
- A wrong password for an account without a password (never activated) costs the same hashing as any other wrong password.
- Lockout comes after 5 failures and lasts 15 minutes. A correct password does not reset the count while a second step is pending.
- TOTP accepts the current step plus or minus one, and never a step already used: the save of the last used step must succeed. Recovery codes are stored one by one with the password hasher, which uses PBKDF2 with a salt, and each works once.
- Passkeys:
  - user verification and discoverable credentials are required, and attestation is `none`;
  - the RP ID is the AppHost parameter `passkey-server-domain`, `localhost` locally;
  - outside Development the API refuses to start without a real host name there, and origins must match it exactly over https;
  - request options name no account;
  - each challenge works once: its cookie is cleared after every attempt, and a used challenge is recorded on the account for 10 minutes, because synced passkeys keep a sign count of 0;
  - a passkey sign-in counts as MFA, and a password lockout does not block it;
  - at most 10 per person; `/auth` request bodies are capped at 64 KB, and credential JSON at 16 KB;
  - adding one follows the enrolment rule;
  - removing one needs a fresh two-step sign-in, and is refused for the last factor of someone who needs MFA.
- An audit written after its change has committed uses no cancellation token (`AuthAudit`, the platform handlers, the code reissue), so a client that goes away cannot skip it; only a crash or a failed insert right after the commit can.
- Enrolling or removing a second factor rotates the security stamp and ends all of the person's sessions. The device that made the change gets a new session with its original sign-in time.
- Anonymous `/auth` POSTs are limited per IPv4 address or IPv6 /64: `Auth:SignInAttemptsPerMinute`, 60 by default.
- Operator bootstrap:
  - the AppHost parameter `operator-sign-in-name` (default `operator@platform`) names the account;
  - the generated, persisted secret `operator-activation-code` is its code, which you read on the Aspire dashboard;
  - the migrator creates the operator once, and issues a code only when the parameter value changes, so an expired code needs a new value.
- An operator can have one admin invitation pending per company, and none once the company has an activated admin. A new invitation cancels the pending one: that account is deactivated and its codes are revoked.

## API conventions

- Every problem answer carries a `code`. `Problems.Of` sets it; `ProblemCodes.AddDefault` fills in framework answers by status.
- Request and response types of the business endpoints are source-generated in `Json/ApiJsonContext`: web defaults, strict numbers, enums as strings, and every field written, null included. The HTTP JSON options match, so a stored answer and a live one look alike and the document's required fields are always present. An optional request field gets a `= null` default, which the document shows as optional. `ApiJsonContextTests` names the namespaces it covers. The `/auth` types still use reflection.
- `docs/openapi/v1.json` is the published contract, and `OpenApiTests` (in `tests/Attendance.Api.Tests`) fails on any drift. To update it, run `ATTENDANCE_WRITE_OPENAPI=1 dotnet test tests/Attendance.Api.Tests`, then `npm run contract` in `web/attendance-web`, and commit both files.
- Names go through `PlainText.Clean`: employee and admin display names, and team and company names. Each is trimmed and length-checked, and refused when it holds a control character (line breaks and tabs included), U+2028 or U+2029, or a bidirectional formatting character (the embeddings, overrides and isolates U+202A to U+202E and U+2066 to U+2069), checked per code point. Names keep other invisible characters, such as the joiner U+200C that some scripts need. Passkey names, which only their owner sees, are only trimmed and shortened.
- Personnel numbers go through `PersonnelNumbers`: after trimming, only A-Z, a-z, 0-9 and `- _ . /`, with at least one letter or digit, at most 50 characters (owner decision 2026-12-02). Letters from other alphabets, long dashes, spaces and invisible characters therefore cannot make two numbers look alike; `P-10` and `P-1O` still can. The check constraint `CK_Employees_PersonnelNumber` holds the same rule for direct writers such as the demo seeder. The Phase 6 payroll export is a dummy (owner decision 2026-12-02); a real export would have to write the column as text, so `007` stays `007` in a spreadsheet.
- Adding an employee:
  1. The personnel number is checked first.
  2. Under the company lock, the account is created, or a pending employee account of that company gets a new code.
  3. The employee row is written last.

  A retry finishes a half-done add. The endpoint takes no Idempotency-Key, so no plaintext code is ever stored; the answer is `no-store`, as is every answer that carries an activation code.
- Every endpoint declares its answers (`Produces`, `ProducesProblem`), the `/auth` ones included, because the web app's client is generated from the document. `ProblemDocument` adds the required `code` to the problem schemas (and `offsets` and `unknownTeams` to validation problems) and `Retry-After` to every 429 and 503; `EntityTags.Document` declares `If-Match` on the versioned writes and `ETag` on their answers, `EntityTags.DocumentAnswer` the `ETag` on every other answer that sends one (reads, creations, deactivate, reactivate, the second-factor reset); `AuthDocument` lists the four sign-in steps as the enum of `next`. `OpenApiTests` compares the in-process document with `docs/openapi/v1.json`, with no database or Docker needed.
- Versioned resources (company settings, teams, employees) answer with an `ETag` holding their version, and a change needs it in `If-Match`: 428 `precondition-required` without it (`*` counts as missing), 412 `stale-version` when it is old, also for a change that would change nothing. The exceptions are a team's managers change that already matches, and an employee edit, which checks each half on its own (below). `EntityTags` reads and writes the header for every such endpoint.
- An id of another company answers 404 `not-found`, like a missing one, wherever it sits: path, query or body. `CrossCompanyTests` reads `docs/openapi/v1.json` and fails when a uuid in the contract (a parameter, or a property of the JSON body or its items) has no cross-company attempt. Each attempt is first made with the company's own ids and must succeed, so a wrong path cannot pass as a 404. Only the operator's platform paths and the client-chosen `Idempotency-Key` are exempt.

## Employees

- `/api/v1/employees`, for company admins:
  - `GET` lists in pages by personnel number: `after` is the previous page's `next`, `limit` runs from 1 to 200 (default 50), and `teamId` and `status` filter;
  - `GET /{id}`;
  - `PUT /{id}` sets the display name and the team (null means no team);
  - `POST /{id}/deactivate` and `POST /{id}/reactivate`;
  - `POST /{id}/activation-code` (password reset) and `POST /{id}/second-factor/reset`;
  - `POST /import`, `text/csv`, at most 500 rows (`EmployeeCsv.MostRows`) and 1 MiB (`EmployeeEndpoints.LargestImport`, the same as the gateway's cap);
  - `GET /{id}/data-export`, one person's data as a JSON file (FR-20; the data export, below).

  PUT rather than PATCH: both fields are always sent, so "no team" needs no rule for absent against null.
- An employee's version is `{employee row version}.{account concurrency stamp}` (`EmployeeVersion`), so a change on either side changes it. A sign-in that updates the account row (a failed attempt, a TOTP step) changes it too.
- An edit checks each half against its own part: a team change against the employee part, a rename against the account part. A half that already matches is done, so a retry after a partial failure completes instead of answering 412. The team change commits with its `employee.team-changed` audit. The rename is audited (`employee.renamed`) after the account commits, so the audit never records a rename that did not happen; a crash or a failed audit insert right after that commit, or a retry after a lost commit acknowledgement, can leave a rename unaudited. `teamId` is required (`JsonRequired`), so leaving the team out cannot drop it; a missing display name gets the field's own 400.
- Deactivation runs under the company lock and can be repeated safely.
  1. The attendance side commits first: the employee becomes inactive, an open shift is flagged `MissingClockOut` whatever its length, and the person's manager links are removed (their teams' versions bump). All of it is audited (`employee.deactivated`, plus `shift.flagged` per shift).
  2. The account then becomes inactive and its sessions are deleted at once. A sign-in racing it keeps its session only until the next security-stamp check (1 minute), which refuses an inactive account.
  3. The company's Manager roles are synced.

  Answers carry `accountActive` beside `status`, so a deactivation that stopped half way shows, and repeating it finishes. Adding a pending employee again while a deactivation lands between its two locked steps can answer 201 with a code the inactive account cannot use. Reactivation restores the employee and the account, not the manager links. A clock-in racing a deactivation can still open a shift afterwards; the Phase 5e sweep flags it.
- Both resets need the admin's own two-step sign-in within the last 10 minutes and a current security stamp (`FreshSignIn.AllowsAsync`, the rule for a person's own factor changes; owner 2026-12-01), else 403 `reauthentication-required`. They run under the company lock and need an active employee and account (409 `employee-inactive`). Each rotates the security stamp and deletes every session at once. ASP.NET Core 11 checks the stamp in the two-step sign-in cookie, so a sign-in waiting for its second step fails too. Each is audited after the account commits (`employee.password-reset`, `employee.second-factor-reset`), never with a code. The audit counts what the deletes removed, and keeps the most any attempt removed when the execution strategy runs the work again.
  - The password reset removes everything that signs in on its own:
    - the password becomes a random hash nobody knows;
    - every passkey is deleted;
    - any lockout is cleared;
    - earlier codes are revoked, and a new one is issued (`no-store`, `ActivationCodeResponse`).

    The authenticator and recovery codes stay, since they only work after a password. An account that never activated keeps no password, so it stays pending, and adding the same employee again reissues its code (201) as before. An account that once had a password stays `activated` (a password was set once), so adding it again answers 409 `personnel-number-taken`.
  - The second-factor reset turns `TwoFactorEnabled` off and deletes the authenticator key, the recovery codes, a pending enrolment and every passkey. The person signs in with the password and enrols again where MFA is required. The answer is the employee with its new version.
  - When both the password and a device may be in someone else's hands, reset the password first, then the second factor. In the other order the other person can sign in between the two resets and set up an authenticator, which the password reset leaves in place, so the second-factor reset is needed again. Either order ends with the new code as the only way in.

- The CSV import (`ImportEmployeesHandler`):
  - Parsing (`EmployeeCsv`):
    - the header `personnelNumber,displayName,localName,team` is required (the team column is optional), so a header in another language is refused instead of imported;
    - `,` or `;`, whichever the first line with a separator has more of outside quotes;
    - RFC 4180 quotes; LF, CRLF or CR line ends; strict UTF-8 with or without a byte-order mark;
    - blank lines are skipped without being stored, reading stops just past 500 rows, and at most five fields of a row are kept; a row with data only past its fifth field is still kept, so it is reported as `row: columns` instead of vanishing.
  - The whole file is validated first, with two batch lookups: `IAccountDirectory.FindManyAsync` on the indexed normalised name, and `IEmployeeRoster.FindManyAsync`. It checks:
    - each field, by the same rules as a single add (`PersonnelNumbers`, and `PlainText` for the display name);
    - duplicates inside the file (personnel numbers ignoring case);
    - numbers or names held by someone else, including a sign-in name that belongs to an admin or an activated non-employee;
    - unknown teams, matched by name ignoring case.

    Any problem gives 400 `import-rejected` with every problem keyed `line N: field`, plus `unknownTeams`, and nothing is saved (owner decision 2). A pair that only the database collation treats as equal (for example `ß` and `ss`) passes this check and fails at the add.
  - Then each row goes through `AddEmployeeHandler`. A row whose personnel number and sign-in name already belong to the same employee is `Unchanged` and gets no new code, so codes already handed out stay valid; a lost code is reissued with the password reset.
  - Rows are added one by one, without the request's cancellation, so a disconnect does not stop a file half-way. A race between the check and the add is reported as a `Failed` row with its problem code. Two runs of the same file at once can make the later one reissue codes for rows the earlier one has just added.
  - The answer is `no-store`, and the run is audited as `employees.imported` with the counts.
  - The gateway gives the import route its own time limit (`Gateway:RateLimits:ImportRequestTimeout`, 3 minutes) instead of the 30 s of every other request.

- The data export (`ExportEmployeeDataHandler`, `DataExportViews`; owner decision 2026-12-02: one JSON file):
  - It holds:
    - the employee, never its version;
    - the account, through `IAccountDirectory.ExportAsync`, which checks the company first: roles, two-step sign-in, whether an authenticator exists, recovery codes left, lockout, failed sign-ins, passkey names, sessions and activation-code dates;
    - every shift, in time order, exactly as `ShiftHistoryViews.Response` shows it to the employee, through the shift history's own projections (`HistoryProjections`) and corrector names (`CorrectorNames`);
    - the audit events about the person: their employee record, account and shifts.
  - Never in the file: a password hash, a stamp, a token value, a passkey key or credential id, a session key or ticket, a code hash, the time provider's raw reply, or a stored idempotency answer. `DataExportViewsTests` walks the file's types for such fields, and the end-to-end test looks for every stored secret in the body and in its unescaped values (the JSON writer escapes characters such as `"` and `+`).
  - Actors read as `self`, a display name or the system actor. What the person did to others keeps only the time and the action, with no entity and no data, so colleagues' data stays out.
  - The file is built in memory and sent whole, `no-store`, as `employee-data-<personnel number with / as _>-<company date>.json`. Thirty years of records come to about 12 to 22 MB.
  - It is audited as `employee.data-exported`, with the counts as data, after every read and before the answer, so no data leaves unaudited.
  - `EfEmployeeDataReads` sends the person's entities as one JSON parameter (`EF.Parameter(...).Contains`), so the database sees one query shape whatever the count; `EmployeeDataReadsTests` pins it. By default EF Core 11 sends one parameter per value up to about 2,090 values and switches to JSON only above that. The audit read scans the company's audit rows, since the only index is on time.
  - Not covered: admins, who have no employee record; past manager assignments, since only current ones are shown; and a consistent snapshot, since a clock-in racing the export may be missing.

## Demo accounts

- Owner decision 2026-12-01 (demo proof of concept): the AppHost parameter `demo-accounts` (default `true`, also when published) makes the migrations job run `DemoAccounts.EnsureAsync`. It creates:
  - Demo AG, with a fixed id and code `demo`;
  - "Demo team", with a fixed id;
  - `demo@platform`, `admin@demo`, `manager@demo` and `employee@demo`, with the README's passwords and authenticator keys (`DemoCredentials`).
- Each run repairs only drift from the README:
  - the company is active with default settings;
  - the accounts are active and not locked out, and have the documented password: checked with the hasher, reset with `ResetPasswordAsync` plus `RedeemAsync`, or `IssueAsync` plus `RedeemAsync` for the operator;
  - the documented key with two-step sign-in on, and no passkeys or recovery codes; the employee has no second factor;
  - both employees are active in the team; the manager manages it, and the employee manages nothing.

  A run with nothing to repair writes nothing. Audits use the actor `system:demo-accounts`. A failed repair is logged and does not fail the migrations run; the next run tries again. A failed switch-off fails the run.
- `demo-accounts=false` makes the job run `RetireAsync`: the four accounts are deactivated (sessions deleted), and then Demo AG and every company whose `company.created` platform audit names the demo operator are suspended, again on every run while the demo is off. A company that keeps changing does not stop the others; any failure fails the run, and what was already switched off is still audited. Admins it invited into other companies stay out of reach, so real customers start on a fresh database with the demo off, and the demo never runs where real companies live.
- `OperatorBootstrapper` ignores `demo@platform`, and the configured operator may not use that name.
- The values live in `DemoCredentials`, the README and `.gitleaks.toml` (an exact allowlist); `DemoAccountTests` checks that the three agree.
- Phase 9: set `demo-accounts` per environment. Once authenticator keys are stored protected, the migrator needs the API's data-protection setup to write the demo keys.

## Teams and managers

- `/api/v1/teams`, for company admins: `GET` (an array), `POST`, `PATCH /{id}` (rename) and `PUT /{id}/managers`, which replaces the list (at most 20 active employees of the company). Both changes need the team's version in `If-Match`, and a managers change bumps it. Names are trimmed, 1 to 100 characters, and unique per company, case-insensitively through the database collation. `POST /api/v1/employees` takes an optional `teamId`; adding a pending employee again moves them to that team.
- A manager is an employee linked to a team in `TeamManagers`, and the account's Manager role follows the links. `PUT .../managers` runs under the company lock: it commits the links, then, whatever the outcome (a refusal included), sets the Manager role of every account in the company from all of the company's links. `SyncManagerRolesAsync` writes `AspNetUserRoles` directly, only for the company's accounts, so a sign-in that changes the account row cannot make it fail. A failure in between leaves roles out of step until the next managers request in the company repairs them all; meanwhile a role without links sees no team, and links without the role are refused by the policies.
- The client's cancellation is honoured until the links commit; the role sync ignores it, and `InTransactionAsync` commits without a token, so finished work is never rolled back by a disconnect.
- The links commit on the attendance connection inside the accounts transaction. The execution strategy is ambient, so a transient error re-runs the whole work; `ReplaceManagersAsync` therefore starts by clearing the attendance change tracker, and a request whose managers already match is answered 200 even with an old version (RFC 9110 allows it for a change that already succeeded), so the re-run, or a client retrying after a lost answer, does not get a false 412.
- The Manager role needs a second factor. The next security-stamp check (`Auth:SecurityStampInterval`, 1 minute) turns `mfa_required` on in an open session; the new manager can then only enrol a first factor within 10 minutes of signing in, so usually after signing in again, and cannot clock before. A removed manager keeps the role until that check.

## Gateway

- `src/Attendance.Gateway` (YARP) is the only published endpoint; the API is internal. Locally the gateway listens on http://localhost:5080 and the API on 5180.
- It forwards every path to the API through service discovery, except `/health` and `/alive`, which it answers itself.
- Its limits (`Gateway:RateLimits`), in order:
  - a token bucket per client address (IPv4, or IPv6 /64; 600 tokens refilling 10 a second);
  - 50 requests in flight per address and 1,000 in all;
  - a 30 s timeout per request, 3 minutes on the employee import route (504 `gateway-timeout`; YARP's own cancellation is handed to the timeout middleware, and YARP's activity timeout on each cluster is 5 s (`ProxyGrace`) longer than its route's limit, so a slow API answer always gets the gateway's own 504 with its body: with equal timers YARP's bare 504 once won the race in CI. A connection attempt that gets no answer still ends in YARP's bare 504 after its 15 s connect timeout; a refused one gets YARP's bare 502 at once), and uploads of at least 1 KB a second;
  - request bodies of at most 1 MB (413 `request-too-large`): by their `Content-Length` before proxying, and for chunked bodies by Kestrel while streaming, its error turned into the same answer; gRPC is refused (415).

  The per-user and per-company clock limits and the sign-in limit stay in the API, because only the API can read the session. The gateway's own `/health` and `/alive` endpoints are exempt from limits (`DisableRateLimiting` in service defaults); any other path, `/health/x` included, is limited and forwarded.
- It sets `X-Forwarded-For` and `X-Forwarded-Proto`, replacing whatever the client sent. `TrustedForwarding` (service defaults) sets up both services the same way: forwarded headers are read only from the configured networks, loopback when none are configured in Development, with one hop.
- Every 429, from the gateway or the API, is the same problem (`rate-limited`, `Retry-After`), written by `RateLimitAnswers` in service defaults, which also holds `ClientAddress`.
- Locally, Aspire's own proxy sits in front of each service, so the gateway sees one address for every client. The per-address tests therefore run in `tests/Attendance.Gateway.Tests` against a real Kestrel, with clients bound to 127.0.0.2 and 127.0.0.3. The end-to-end browser client reaches the API only through the gateway, whose limits the fixture raises; `HealthTests` alone reads the API's own health directly.

## Metrics

- `aspire run` (run mode only) adds Prometheus `v3.16.0` and Grafana `13.3.1` from `src/Attendance.AppHost/observability/`. Grafana shows the "Attendance core metrics" dashboard to anonymous viewers; the admin password is the generated secret parameter `grafana-admin-password`. Production monitoring is decided in Phase 9 (owner, 2026-12-01).
- Metrics are pushed, not scraped. Service defaults export over OTLP per signal: everything to the Aspire dashboard, and metrics also to Prometheus's OTLP receiver when `Observability:PrometheusOtlpEndpoint` is set. The OpenTelemetry SDK refuses `UseOtlpExporter` next to a signal's own `AddOtlpExporter`, so every signal adds its own.
- Meters: `Attendance.Clocking` (`attendance.clock.actions`, tags `action` and `outcome`: `recorded`, `replayed`, the problem code, `idempotency-key-required` from the endpoint, or `failed` when the request throws), `Attendance.TimeSources` (requests, round trip and skew per provider, with explicit buckets), plus ASP.NET Core, HttpClient and runtime metrics. Every clock answer carries its outcome, and `ClockSteps.CountAsync` records it exactly once, in a `finally`. Rate-limit refusals never reach the handler; they show through ASP.NET Core's limiter counter. Health endpoints are left out of HTTP metrics.
- The Prometheus exporter sends no headers (the dashboard's API key stays with the dashboard) and pins cumulative temporality. Per-signal exporters ignore the `OTEL_EXPORTER_OTLP_{LOGS,METRICS,TRACES}_*` variables; only the general ones apply (a Phase 9 note).
- Skew can be negative, so a histogram's `_sum` is no counter: the dashboard shows its median from the buckets. A counter series begins at its first event, which `rate()` cannot see; that is acceptable locally.
- Prometheus names follow the OTLP translation: dots become underscores, seconds gain `_seconds`, counters gain `_total`, and `service.name` becomes the `job` label (`api`, `gateway`, `worker`).
- The end-to-end fixture runs both (`Observability:Grafana=false` leaves Grafana out) and exports every second. `MetricsTests` checks that one clock-in raises the counter by exactly one, triggers a real rate-limit refusal and then requires data in every dashboard panel, and checks that Grafana's data source answers and the dashboard is provisioned.

## Clocking

- `/api/v1/me`: `POST clock-in`, `POST clock-out`, `GET status`, `GET timesheet?from&to` (local dates, at most 31 days). A member may clock only with an active employee row in an active company; these 403s come before the key is claimed and are never stored.
- Clock actions take no body and need an `Idempotency-Key` UUID header (`IdempotencyKeyHeader`, which also documents it in OpenAPI).
  - Stored, replayed byte for byte: 201 and 200, and the 409s `already-clocked-in`, `not-clocked-in`, `clock-out-past-limit`.
  - Released, so the same key can retry: 409 `request-in-progress`, `concurrent-change` and `clock-out-before-clock-in`, 422, 429, 503.
- `ClockSteps` holds the shared flow. The claim ignores client disconnects, and any failure before a time is stamped releases it. The provider is asked with no transaction open; once a time is stamped, the save ignores client disconnects. If a slow request lost its claim to a retry, it answers `request-in-progress` rather than an answer that was never stored. The answer body is serialised before the save (`IClockAnswers`), so it commits with the writes.
- Only a conflict on `ClockingConstraints.OneOpenShiftPerEmployee` means "already clocked in"; any other conflict is released as `concurrent-change`.
- FR-12: an open shift past the company limit is flagged at the next clock-in, in its own commit, before the new shift opens. A clock-out past the limit is refused with a stored 409, flags the shift and writes no clock event; a later clock-out answers the same without asking a provider.
- Durations are whole seconds, truncated. Day and period totals add up closed shifts only; open and flagged shifts have no duration.
- `CachedClockSettings` keeps each company's zone, limit and status in HybridCache, in process only, for 60 s. `CompanyRegistry.ChangeAsync` removes the entry; other replicas, and a read already under way during the change, may keep the old values for up to 60 s.
- `ApiRateLimits` holds every limiter setting and writes every 429 (`rate-limited`, with `Retry-After`), the sign-in limit's included. Clock actions (`ClockAction` metadata) are limited per user and per company: `Clocking:ActionsPerUserPerMinute` (30) and `Clocking:ActionsPerCompanyPerMinute` (1,200). The limiter counts per API replica, so N replicas allow N times these numbers.
- End-to-end tests with a time budget join `[Collection(SerialTiming.Name)]`, which runs alone, so the budget measures the code and not the parallel suite's load (the 500-row import once took 30.7 s among the parallel tests).
- End-to-end tests that clock join `[Collection(SerialClocking.Name)]`. The fixture points both providers at `FakeTimeSources`, which answers the real Zurich time unless a test scripts an instant, a delay or a status, and that collection runs alone. To clock at a fixed instant, script both providers alike (`Answer`): two agreeing providers outvote the server clock.

## Corrections and manager views

- `/api/v1/attendance/shifts` (FR-13, FR-14): `POST` adds a manual shift, `PATCH /{id}` corrects its start, its end or both, `POST /{id}/void` voids it, and `GET /{id}/history` lists the original punches and every correction with who made it and why.
  - Writes need the `Manager` policy (a manager or a company admin, second step done), an `Idempotency-Key` and a reason (`PlainText`, at most 500 characters, one line). `PATCH` and void also need `If-Match`, so a void from a stale copy cannot discard a colleague's correction. Write answers carry the new version in the body and the ETag.
  - Reach (`ShiftScope`): the policy refuses a plain employee (403). Within it, an admin reaches the whole company, and a manager the employees of the teams they manage plus their own shifts (owner decision 2026-12-01). Changing one's own shifts also needs a current team link, so a Manager role left over without team links reaches nothing. Anything else answers 404 `not-found`, like another company's id. The history also opens for the employee whose shift it is (`MayReadAsync`).
- Manual times are local wall times, `yyyy-MM-ddTHH:mm[:ss]` with an optional offset (`ManualTimes`). `CorrectionSteps.TryResolve` maps them in the company zone through `ManualTimeResolver`: 400 `time-skipped` in the skipped spring hour, `offset-required` with both offsets listed in the repeated autumn hour, `offset-invalid` for an offset that does not apply. A time later than the server clock plus the 2-minute clock tolerance is `time-in-future`: a sanity bound, not an attendance time.
- Shift rules (`Shift.AddManual`, `Correct`, `Void`):
  - the end must follow the start (`end-not-after-start`), and an added or corrected shift must be shorter than 24 hours (`shift-too-long`), a typo guard that still lets a real 15-hour shift past the 14-hour limit be entered;
  - a corrected end closes an open or flagged shift; a corrected start alone keeps an open shift open and moves its work date;
  - voiding keeps the times and frees the one-open-shift index; a voided shift cannot change again (409 `shift-voided`).
- Every change raises `Shift.Revision`, clock-outs and flags included, and the version in answers, ETags and `If-Match` is that number. It is set before the commit, so a stored and replayed answer carries the right version; the row version still guards against writers that do not take the employee lock.
- Each write runs in one transaction under the application lock `employee-shifts:{company}:{employee}` (`EfShiftEdits`): load, version check, overlap check, then the change, an insert-only `ShiftCorrections` row with the before and after snapshots, the audit event and the staged idempotency answer.
  - Overlap (409 `shift-overlaps`) against any other shift of the person that is not voided: a closed shift covers its times, an open shift reaches to infinity, and a flagged shift counts only at its start until its end is known: a shift flagged at the next clock-in (FR-12) always has a later shift, and an open-ended flagged shift would block every later fix. Touching ends do not overlap. A corrected shift is checked by the same rule (`CorrectionSteps.ExtentEnd`). The cost: a shift added inside a flagged shift's real hours blocks setting its end later (409 until one of them is voided).
  - No month lock: the Phase 6 lock is a dummy endpoint (owner decision 2026-12-02).
  - Clock-in neither takes the employee lock nor checks overlaps: a manual shift or a corrected end may lie up to 2 minutes ahead (the clock tolerance), and a clock-in inside that window overlaps it.
- The idempotency hash is SHA-256 over a JSON array of the action, the target, every input and the version (`CorrectionSteps.Request`), so no two inputs run together. Validation and reach are checked before the key is claimed. A refusal, a conflict or an exception after the claim releases it (`CorrectionSteps.RunAsync`). Each attempt inside the lock first returns an answer already completed under its claim (`IIdempotencyStore.CompletedAnswerAsync`), so the execution strategy's retry after a lost commit acknowledgement replays instead of refusing its own change.
- The employee's timesheet lists voided shifts without counting them, so their history stays reachable. Shift answers carry `manual`, `corrected` and `version`.

- Manager views (FR-15), for the `Manager` policy:
  - `GET /api/v1/attendance/shifts?from&to` with optional `employeeId`, `teamId`, `flag` (`missing-clock-out`, `manual`, `corrected`, `voided`), `after` and `limit`: the shifts in reach by work date (at most 31 days), ordered by start and id and keyset-paged with `ShiftCursor` (the start's UTC ticks and the id; `limit` 1 to 100, default 100; `next` is null on the last page). Items carry the employee's id, personnel number, display name (one batch from the accounts database) and team, and the shift answer.
  - `GET /api/v1/attendance/presence` with an optional `teamId`: the open shifts in reach, oldest first. A flagged shift is not presence.
  - `EfShiftViews` applies the read reach (`ShiftScope.MayReadAsync`) in SQL: an admin sees the company, anyone else the employees of the teams they manage plus their own shifts, so a Manager role left over without team links still lists its own shifts, which the corrections refuse. An employee or team outside reach answers 404. A team filter needs a team the caller manages (any team, for an admin), so a manager who only belongs to a team filters by their own employee id instead. The team filter follows the employee's current team. Presence has no page limit: one row per open shift in reach.
  - `GET /api/v1/attendance/people`: the teams and people in reach, for the web app's filters and its add picker. `IShiftViews.ReachAsync` applies the same reach in SQL (an admin the company; anyone else the teams they manage, their members and themselves), teams by name, people by personnel number, inactive people included and marked; names come from `IAccountDirectory`.
  - `ShiftId` is comparable (`IComparable` and the operators), so EF Core translates the keyset comparison to `[Id] > @after`. Manual shifts often share a start, so the id breaks the tie. `CompareTo` follows SQL Server's uniqueidentifier order (`SqlGuid`), so a comparison in memory pages like the database.

## Audit log

- `GET /api/v1/audit-events?from&to` (FR-18), for the `CompanyAdmin` policy, with optional `actor`, `action`, `after` and `limit`: the company's `AuditEvents`, newest first, keyset-paged on (time, id) with `TimeCursor` (`limit` 1 to 100, default 100; `next` is null on the last page). `from` and `to` are whole days in the company's zone, at most 31, between 2000-01-01 and 2999-12-31 (days near the calendar's ends cannot become instants).
  - `actor` and `action` match whole values as the rows show them (`user:<id without hyphens>`, `system:demo-accounts`, `team.created`), at most 100 characters each, ignoring case (the database's default collation) and trailing spaces (SQL Server's `=`). `data` is the stored JSON object.
  - The log holds clock actions and refusals, corrections, company, team and employee changes, and the sign-ins and factor changes of the company's people. Operator and platform events (`PlatformAuditEvents`) have no read endpoint.
- `AuditEventId` and `ShiftId` compare through `SqlOrder`, SQL Server's uniqueidentifier order, so EF Core translates the keyset comparison and memory agrees with the database. `TimeCursor` encodes both cursors.

## Payroll samples

- `/api/v1/months`, for company admins, answers with samples (owner decision 2026-12-02: no real payroll):
  - `GET ?year` (2000 to 2999, the audit query's bounds) lists the twelve months, all `Open`;
  - `POST /{yyyy-MM}/lock` answers `Locked` and keeps nothing, so the list still says `Open`;
  - `POST /{yyyy-MM}/reopen` needs a reason under the correction rule (`CorrectionSteps.Reason`: at most 500 characters on one line) and answers `Open`;
  - `GET /{yyyy-MM}/export?format=csv|xlsx` sends `payroll-sample-yyyy-MM.csv` or `.xlsx`.
- The endpoints live in `src/Attendance.Api/Payroll` with no handler, no table and no audit row, and every OpenAPI description says they are samples. A month must be exactly `yyyy-MM` (`PayrollMonths`), checked in the handler rather than by a route constraint, so a bad month answers 400, not 404.
- The sample (`PayrollSample`) holds two made-up people, SAMPLE-001 Anna Muster and SAMPLE-002 Beat Beispiel, on the first three weekdays of the month: a `shift` row per shift and a `day` row per person and day.
  - CSV: UTF-8 with a byte-order mark, CRLF, RFC 4180 quoting, invariant numbers.
  - XLSX: one sheet written with DocumentFormat.OpenXml 3.5.1, text as inline strings and hours as numbers formatted `0.00`; the unit tests run the SDK's validator on a generated workbook.
- `PayrollDocument` completes the contract: `format` is required and is `csv` or `xlsx`, `month` has the pattern `yyyy-MM`, and `year` has its bounds, so the Phase 7 client is generated with them.
- There is no retention purge and no contract-end export or deletion (owner decisions 2026-12-02): `RetentionYears` is stored and checked (5 to 30), but nothing acts on it.

## Worker jobs

- `src/Attendance.Worker` hosts `JobScheduler` and the Redis lock (`RedisJobLock`, `AddRedisJobLock`), so only the worker depends on Redis. Each `IJob` runs at start, then every `Interval`; `Jobs:Enabled=false` (the end-to-end fixture) only starts the job metrics at 0. The runner, contracts and metrics live in `src/Attendance.Application/Jobs`; the jobs and `AddJobs` in `src/Attendance.Infrastructure/Jobs`.
- The worker connects as `attendance_worker`, a member of `attendance_jobs` (generated AppHost parameter `sql-worker-password` locally; `ConnectionStrings:attendance-worker` in a deployment). Its rights: SELECT on `Tenants` and `Shifts`; SELECT on `Employees([TenantId], [Id], [Status])` only; DELETE, and SELECT on `IdempotencyKeys([TenantId], [ExpiresAtUtc])` only, so it cannot read stored answers; EXECUTE on the two job procedures. It cannot update a shift or write an audit row directly. `DatabaseSecurityTests` pins them. The migrator creates both logins through `LoginBootstrapper` (`Database:ApiLogin`, `Database:WorkerLogin`).
- Three procedures run `EXECUTE AS OWNER` (the schema owned by `dbo`), and a test pins that no other module does. `security.CompanyDirectory` (no parameters, `attendance_app` only) returns every company's id, code, name, status and zone in name order for the operator's list (`GET /api/v1/platform/tenants`). `security.CompaniesForJobs` (no parameters) returns every company id, suspended ones included, in id order. `security.FlagMissingClockOut` decides the rule itself in one statement: it flags one open shift that is past the company limit plus the clock tolerance on the database's clock, or that belongs to an inactive employee, raises its revision, and writes the audit row (`system:missing-clock-out-sweep`, `shift.flagged`, data built in SQL: `{Reason, FlaggedAt, AttendanceTime: false}`) in one transaction. It returns the reason, or NULL when there is nothing to flag. So the worker's login can do nothing the sweep would not do.
- `JobRunner.RunOnceAsync` takes the Redis key `attendance:jobs:<name>` with a random token (`SET NX PX`, released by compare-and-delete), and the run's token cancels 30 s before the lock's time runs out. Outcomes: `completed`, `lock-held` (another run holds the lock), `lock-unavailable` (Redis down or slow), `timed-out` (the budget fired, whatever exception the cancellation surfaced as) and `failed`. Only the worker's own stop ends a run without an outcome; a failed release is logged, and the key expires; the scheduler also logs anything that escapes a run, so no job's schedule stops. A run overlapping after a lost lock is harmless: a flag is one atomic statement that only changes an open shift, and deletes are idempotent.
- Both jobs take the companies one at a time (`CompanyCursor`), and each run starts where that worker process's last run stopped, so a budget cut resumes at the company it interrupted; a restarted or another worker starts from the first company. A company that fails is logged, the others go on, and the run ends `failed`.
- `missing-clock-out-sweep` (every 5 min, lock 4 min), per company: open shifts older than the company limit plus the 2-minute clock tolerance (`ClockRules.Tolerance`), and open shifts of inactive employees, which a clock-in racing a deactivation can leave. "Now" is the database's clock (`SYSUTCDATETIME()`), never the worker's. A flagged shift refuses every clock-out as past the limit (Phase 4), so the tolerance covers the time between a clock-out reading its trusted time and committing: a clock-out stamped within the limit has committed long before the sweep may flag the shift, unless it spends more than 2 minutes between the two, or both time providers agree on a time more than 2 minutes behind the database's clock (known limitations). The sweep's query only finds candidates; the flag procedure decides each one, so a shift that changed meanwhile is simply not flagged.
- `idempotency-cleanup` (hourly, lock 10 min), per company: `DELETE TOP (500)` of keys past `ExpiresAtUtc` (compared with `SYSUTCDATETIME()`), repeated while a batch is full.
- Metrics (`Attendance.Jobs`): `attendance.job.runs` by `job.name` (Prometheus `job_name`, since `job` is the service) and `outcome`, and `attendance.sweep.flagged` by `reason`. Every known tag set starts at 0, so the dashboard and `EveryDashboardPanelShowsData` see series with the jobs off. Flags made at a clock action or a deactivation are audited, not counted there.
- The end-to-end `JobTests` (collection `SerialJobs`) run the jobs in-process with the worker login and the fixture's Redis.

## Time sources

- The API registers the sources with `AddTimeSources`; the defaults are the real providers.
- Order: time.now, then time.foo (owner choice 2026-11-30, replacing Azure Maps). Both are free and need no key; time.foo allows 120 requests a minute per IP.
- `TrustedClock` (Application) accepts a reading only if the zone, the IANA offset, local against UTC, no cache and the 2-minute server check all hold; two providers that agree outvote a drifting server clock.
- Provider health replaces circuit breakers: 3 failures in a row rest a provider for 30 s, a 429 rests it for its Retry-After, and resting providers are still asked last.
- Live contract tests run with `ATTENDANCE_LIVE_TESTS=1` (`.github/workflows/live-time-sources.yml`, nightly); the time.now attribution link belongs on the app's About screen.

## Web app

- `web/attendance-web`: React 19, Vite 8, TypeScript 7, MUI 9 in deep blue #1F4E79, React Router 8, TanStack Query, react-i18next, React Hook Form and Zod 4. Node 24.22.3 (`.nvmrc`); `.npmrc` sets `engine-strict`, `save-exact` and `ignore-scripts`.
- TypeScript 7 has no compiler API, so oxlint (with `oxlint-tsgolint` for the type-aware rules) lints instead of ESLint, and openapi-typescript runs in the `contract/` workspace with its own TypeScript 5.9. `src/api/schema.d.ts` is generated from `docs/openapi/v1.json` by `npm run contract` and never edited; `npm run contract:check` fails on drift.
- No comments: the local oxlint plugin `lint/no-comments.js` reports every comment.
- The Vite build writes `src/Attendance.Api/wwwroot` (gitignored), so .NET builds never need Node. The API serves it: `UseWebAppFiles` runs before authentication, caches `/assets` as immutable, never serves HTML (its content types leave out `.html` and `.htm`, so the page only comes through the shell with its policy, whatever the spelling of the path), and answers a miss under `/assets` with 404 before authentication; `MapWebApp` answers every other GET or HEAD outside the API with `index.html` through `WebAppShell`; `ClientRoute` keeps `api`, `auth`, `openapi`, `scalar`, `health` and `alive` for the API, and a test checks every mapped route starts with one of them.
- Content Security Policy, only on the app's page: `default-src 'self'; style-src 'self' 'nonce-…'; object-src 'none'; base-uri 'none'; form-action 'self'; frame-ancestors 'none'`. `WebAppShell` puts a fresh nonce in place of `CSP_NONCE`, which Vite's `html.cspNonce` writes and the Emotion cache reads. So: no inline scripts, no `<style>` in components, no `dangerouslySetInnerHTML`, no `data:` assets (`assetsInlineLimit: 0`), and Zod only through `src/app/validation.ts`, which sets `jitless` before any schema exists (Zod's `new Function` probe is a CSP violation; oxlint refuses `import ... from "zod"` elsewhere). The browser tests fail on any violation.
- The gateway adds `X-Content-Type-Options: nosniff` to every answer and HSTS (one year) to HTTPS answers outside Development. GET and HEAD under `/assets/` do not spend the per-address token bucket; every request, assets included, still counts as in flight per address and in all.
- Every API call goes through `createApi` (`src/api/client.ts`): one shared antiforgery token, sent on POST, PUT, PATCH and DELETE, dropped after a 401, a completed sign-in and sign-out (with the query cache), and one retry after `antiforgery-invalid`. Problem `code`s map to messages in the `problems` texts.
- Sensitive calls go through `withReauthentication(useReauthenticate(), call)`: a 403 `reauthentication-required` opens one dialog that signs the person in again with the name fixed (password and second step, or a passkey), then retries the call once; calls while it is open share it. Someone whose only second step is a passkey is offered only the passkey, since their password sign-in has no second step. If the sign-in brings back another person, or the person cannot be read, `leavePage` reloads the app. `leavePage` is the one way to leave for another path with a full reload (sign-out too).
- One home each: `ActivationCodeDetails` (a code shown once, with copy, print and done), `ConfirmDialog`, `Notice` (a success or warning message that takes the focus; key it to repeat one), `LoadMore` (keeps the focus and reports a failed page), `PageTabs`, `useFirstNewFocus` (Load more focuses the first new row once), `markRejectedFields`, `versionTag`, `saveFile`, `addPasskey` (options, the browser, saving; retried whole after a confirmation), `passkeyMessageOf` (every WebAuthn refusal becomes a passkey message, never a network failure), `useAction` (busy, failure and message for a page's actions), `useCopy`, `authenticatorCode` (spaces allowed wherever a code is typed).
- Focus: a new sign-in step or set-up phase moves the focus to its heading (`StepHeading`), and a field the server refused gets the focus through `setError(..., { shouldFocus: true })`, so screen readers hear the change. In Vitest, `src/test/setup.ts` stubs `matchMedia` to answer every query alike: no by default, so pages render their phone layout; `setWideScreen(true)` from `src/test/screenWidth.ts` answers yes (to every query, so test one layout question at a time). Toggle buttons are 48 px tall like the other controls.
- Clocking (`src/clock/clocking.ts`): each tap takes an `Idempotency-Key` from a store keyed by person and action, which survives navigation. A recorded answer or a final refusal (400, 403, 422, the stored 409s) drops the key. Otherwise (no answer, 500, 502, 504, a busy 409 after its one retry, 429, 503) the key stays, so the next tap replays instead of recording twice. A status read drops a key once it shows the key's effect (clocked in for a clock-in key, clocked out for a clock-out key) or once the key is over 10 minutes old: the server keeps answers for 48 h and would replay an old one as a fresh success. A tap on one action drops the other action's key. The button stays busy until the status after a tap has been read, and blocks with `aria-disabled`, so focus stays on it. Clock requests carry no body.
- Queries retry once only for a network failure, a 5xx, 408 or 429 (`worthRetrying`); any other 4xx answer shows at once.
- Times in the hour that repeats when the clocks go back carry their offset (`02:30 GMT+2`), decided in `formatTime` and `formatDateTime`, whose `Intl` formatters are cached (`formatters.ts`); zones from answers go through `shownTimeZone` like the session's.
- Calendar dates (`src/format/calendar.ts`, years 2000 to 2999 only) are computed in UTC so they never shift; today is the company's day (`todayIn(zone)`), never the browser's. The timesheet keeps its period in the address (`?view=day|week|month&date=yyyy-MM-dd`; weeks start on Monday) and falls back to this week on a bad one.
- Team pages (`src/team`): one Team item in the navigation, for the Manager and CompanyAdmin roles, leads to `/team/presence` and `/team/shifts` with tabs, since five bottom-bar items do not fit a 360 px phone. Filters live in the address (`?team` on presence; `?view&date&team&person&flag` on shifts); a team or person outside the people list is ignored. Presence refetches every 60 s and shares one timer for its elapsed times; shifts page through `next` with Load more, as cards on phones and a table from `md`. After a save the focus moves to the message's `output`, which is not a live region, so the message is read once (the row's button may be gone), and stays there when the message is closed; Load more moves the focus once to the first new shift, and a later remount does not take it again. Closing a dialog refetches the team's shifts, and so does a save that ends uncertain, even after the dialog was cancelled meanwhile (`onUnsettled`), so an attempt the server may have recorded shows up in the list. People show as `usePersonLabel` writes them (name, personnel number, a mark for former employees); the add picker offers active people only and starts empty when the person filter shows a former one. `PeriodControls` and `formatPeriod` serve the timesheet and the team shifts. The shift history returns to a team page from router state (`back`, accepted only for `/team/...`).
- Admin pages (`src/admin`): one Admin item for company admins leads to `/admin/employees` (with `/:id`) and `/admin/import`; an admin without the Employee role lands on the list. List filters live in the address (`?team&status`). An edit sends `If-Match`; after a 412 it re-reads and saves once more if the name and team are unchanged, otherwise it shows the current values with a warning. Resets need the record and the account active, and go through `withReauthentication`; when the two disagree, both Deactivate and Reactivate are offered. The import refuses over 1 MiB and non-UTF-8 in the browser and sends the text as `text/csv` with `bodySerializer`; the template is UTF-8 with a byte order mark, semicolons in German.
- Shift edits (`src/team/shiftEdits.ts`): the `Idempotency-Key` follows a fingerprint of the manager, the action, the shift and its version, and the body, so saving the same change again after a lost answer replays it and any change takes a new key. It is kept after no answer, 429, 500, 502, 503, 504 and a busy 409 after its one retry, for up to 10 minutes, and dropped on success and final refusals. `If-Match` carries the version read. A 412 reloads the shift through its history: a time field still showing the old time takes the new one, a field the manager changed keeps the entry, and the next save sends what differs from the reloaded times, so the form always shows what will be saved. A reload that finds the shift voided says so instead. The end of a closed shift cannot be cleared, and a half-typed time (`validity.badInput`, which the field reports as empty) is refused on its field rather than left out. Save stays focusable while it saves (`aria-disabled`, as on the clock button), so the focus does not fall back to the dialog. `offset-required` shows the two offsets as a choice per field (start and end can both ask) and resends `wall+offset`; other time refusals sit on their field.
- Time inputs are native `datetime-local` fields holding the typed wall time as text, never a `Date`: a value in the browser's zone would turn a skipped spring time into the next hour, or pick one of the two autumn times, before the server could ask. `wallTime` turns an answer into the company's wall time, `formatWallTime` shows one. Vitest runs on New York time (`test.env.TZ`), like the browser tests, and a wall-time test switches to Berlin's rules with `vi.stubEnv`. The test setup removes Emotion's `<style data-emotion>` tags after each test: every render goes through `App` (`renderApp`), which makes a new style cache, so a MUI render outside `App` would share Emotion's default cache, whose record of inserted rules outlives the removed tags; and the tags left behind make each later test's role and visibility queries slower until `findBy` waits run out. `setWideScreen` switches the fake `matchMedia` while a page is shown.
- Timers re-render through `useNow` (always, or until a moment, then it stops); event handlers call its `refresh`, and moments such as a retry time are computed outside components, since reading the clock during render breaks the purity rule.
- Activation and recovery codes live only in the dialog or page that shows them, never in the query cache or storage; print shows only the element marked `data-print`. The authenticator QR code is drawn locally as SVG (`QrCode`, `uqr`).
- Texts live in `src/i18n/de-CH` and `src/i18n/en`, one file per area; a test checks both have the same keys and placeholders and that German uses no sharp s. The first language follows the browser (German or English); other languages get German. The choice is kept in `localStorage`. Times are shown in the company's zone through `Intl`.
- `aspire run` starts the Vite dev server (`web`, http://localhost:5173, after `npm ci`) with the Node on PATH; it forwards `/api` and `/auth` to the gateway, so development is one origin too. `Web:DevServer=false` (for example the environment variable `Web__DevServer=false`) leaves it out; the end-to-end fixture does.
- Browser tests: Playwright for .NET in `tests/Attendance.EndToEnd.Tests/Browser`, one serial collection sharing Chromium. Each page records CSP violations and page errors, and must end with none. Screenshots (phone 390x844, desktop 1280x800, German and English, taken with animations finished) land in `artifacts/screenshots`; CI uploads them. `ScreenshotEveryLookAsync` shoots one page in both languages and sizes, an open dialog included (the language button is clicked by a dispatched event, since the dialog hides the app bar); request bodies are read with `BodiesSentAsync`, from an init script that records what `fetch` sends to `/api/` (sign-in bodies are not kept), because Chromium does not report the body of a `fetch(Request)` and `IRequest.PostData` is null for every openapi-fetch call; full-page shots grow the window to the page's height, so fixed bars stay at the bottom, and long lists use viewport shots. Authenticator codes come from `BrowserClient.UnusedCodeAsync`, which hands out each 30-second step once per account (the server refuses a step it has seen); passkeys use Chromium's virtual authenticator (`UseVirtualAuthenticatorAsync`). Clock tests script the fake time services from the browser collection, which runs alone, and reset them when done. A UI pull request merges only after the owner approves its screenshots.

## Layout

- `src/Attendance.AppHost`: Aspire orchestration.
- `src/Attendance.ServiceDefaults`: telemetry, health, resilience.
- `src/Attendance.Domain`, `src/Attendance.Application`, `src/Attendance.Infrastructure`: the layers.
- `src/Attendance.Api`: Minimal API host, internal behind the gateway.
- `src/Attendance.Gateway`: YARP gateway, the only published endpoint.
- `src/Attendance.Worker`: scheduled jobs.
- `src/Attendance.MigrationService`: applies migrations and prepares the API's and the worker's logins, then exits; the API and the worker wait for it.
- `web/attendance-web`: the React app; Vitest tests sit next to the code.
- `tests/`: unit, architecture and end-to-end tests; the end-to-end suite starts the AppHost once and runs against real SQL Server, and drives the app in Chromium.
- `docs/threat-model.md`: STRIDE threat model.
