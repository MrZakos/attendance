<!-- Approved by the owner in Claude Code plan mode on 2026-12-01. Copied unchanged except for redacted references to another private repository. -->

# Phase 3 - Identity and access

## Context

Phases 0 to 2 are merged:
- Phase 0: https://github.com/MrZakos/attendance/pull/1
- Phase 1: https://github.com/MrZakos/attendance/pull/2
- Phase 2: https://github.com/MrZakos/attendance/pull/3 (commit `d2b3211`)

You chose to plan Phase 3 on 2026-11-30. Phase 3 in spec section 7 covers:
- ASP.NET Core Identity;
- activation codes;
- MFA and passkeys;
- lockout;
- the cookie and antiforgery;
- roles and policies;
- the operator route group.

It is done when the sign-in and activation flows pass end to end and MFA is enforced for managers and admins.

Your decisions (2026-11-30 and 2026-12-01):
1. **Sign-in name** is `name@companycode`, for example `anna.meier@muster`. Names are unique within a company.
2. **Session length:** sessions end after 12 hours without use, or after 7 days at the latest.
3. **Employee MFA** is off by default for new companies; a company admin can switch it on. Managers, admins and operators always need it.
4. **Sign-out** ends that device's session at once, so the server keeps a session list.
5. **Operators** may create an admin only while the company has no activated admin.

An independent review of the first draft found twelve problems. All are fixed below; the main ones:
- an MFA bypass for users who only have a passkey;
- antiforgery not enforced on JSON calls;
- the `__Host-` cookies over http;
- the security coverage test that `AspNetUsers` would break;
- code that runs without a company;
- second-factor weaknesses;
- user enumeration;
- operator powers.

Phase 3 ships as **two pull requests**, both reviewed and merged when CI is green; the gate is met after the second:
- **3a:** accounts, sessions, password and authenticator MFA, operator flows.
- **3b:** passkeys.

## Design choices, named before code

1. **Two database contexts.**
   - `AccountsDbContext` holds the global sign-in tables:
     - Identity, schema version 3 hard-coded (overriding `SchemaVersion`), so design time, the migrator and the API build one model;
     - `ActivationCodes`, `AuthSessions`, `DataProtectionKeys`, `PlatformAuditEvents`.
   - It uses the same SQL Server helper as the attendance context (compatibility level 160, `AttendanceExecutionStrategy`) with the history table `__AccountsMigrationsHistory`. Migration commands name `--context`.
   - Foreign keys between the two contexts live only in accounts migrations, which the migrator applies after the attendance ones.
   - These tables have no row-level security, because sign-in happens before the company is known.
   - `DatabaseSecurityTests` gets an explicit allow-list containing only `AspNetUsers`, the one table with a `TenantId` column. It must have no predicate and exactly the planned grants; the other accounts tables join the known-tables list.
   - Every admin action on an account checks that the account belongs to the session's company (404 otherwise).
2. **Users and companies.**
   - `AttendanceUser : IdentityUser<Guid>` with `TenantId` (null for operators), `DisplayName` and `IsActive`.
   - The user name is the full `name@code`; `SignInName` in the domain parses and validates it.
   - Roles are seeded with fixed ids: Employee, Manager, CompanyAdmin, Operator.
   - An FK from `AspNetUsers.TenantId` to `Tenants.Id`. The company code `platform` is reserved for operators.
3. **Companies.**
   - New columns:
     - `Tenants.Code`: unique, `^[a-z0-9][a-z0-9-]{1,29}$`;
     - `TenantSettings.RequireEmployeeMfa`: default false.
   - `Tenants` gains block predicates after insert and after update on `Id`; the API role gets INSERT and UPDATE on it.
   - Work outside a company request goes through Application ports implemented with `TenantDbContextFactory.CreateFor(company)`:
     - `ICompanyRegistry`: add, find, save with ETag;
     - `IAuditLog`.
   - The sign-in components use `CompanyDirectory` (Infrastructure) the same way: it supplies status and the MFA rule. The scoped request context still refuses a request without a company.
4. **Cookies differ by environment, on purpose.**
   - Outside Development: `__Host-` names (`__Host-attendance`, `__Host-attendance-af`, `__Host-attendance-2fa`) and Secure always.
   - In Development, on http: the same names without the prefix, Secure when the request is https.
   - Always: HttpOnly and SameSite=Strict.
   - A unit test pins the production settings. Local runs and CI stay on http, as `CLAUDE.md` requires.
   - The two-factor cookie (`Identity.TwoFactorUserId`, which also holds passkey challenge state) is hardened the same way. "Remember this device" is never offered.
5. **Server-side sessions** (your decision 4).
   - An `ITicketStore` keeps each session in `AuthSessions`: key, user, signed-in time, expiry, and the ticket protected by data protection. The cookie carries only the key.
   - Sliding 12 hours; the 7-day maximum is checked against the stored sign-in time.
   - Sign-out deletes the row, so a copied cookie stops working at once.
   - Expired rows are deleted when read and by the Phase 5 cleanup job.
6. **Revocation.**
   - The security stamp is checked every minute.
   - `ValidateSecurityStampAsync` also requires `CanSignInAsync`: the user is active and the company is not suspended. So a suspension ends sessions within a minute without touching any account.
   - `OnRefreshingPrincipal` copies `amr` and `auth_time`, which Identity would otherwise drop.
7. **MFA is a policy, and no password-only path can add a factor.**
   - **Claims:** the claims factory adds `tenant`, `mfa_required` and `auth_time`. `mfa_required` is true for Manager, CompanyAdmin and Operator, and for Employee when the company rule is on.
   - **Default and fallback policies:** authenticated, plus `MfaSatisfied`, which needs `amr=mfa` when MFA is required. Only `/auth/session`, enrolment and sign-out use a weaker `SignedIn` policy.
   - **Password sign-in** is our own orchestration, in this order:
     1. unknown name or locked account: a dummy hash, then `invalid-credentials`;
     2. wrong password: the failure counts, then `invalid-credentials`;
     3. correct password, but the account is inactive or the company suspended: `account-inactive` or `company-suspended` (revealed only after a correct password);
     4. authenticator enabled: the second step follows;
     5. MFA required and the user has passkeys: `passkey-required`, and no session;
     6. MFA required and no factor at all: an enrolment-only session;
     7. otherwise: a full session.
   - **Enrolment-only session:** it may set up the first factor only, within 10 minutes of signing in. Enrolling upgrades it to `amr=mfa`.
   - **Sensitive management** (replace the authenticator, new recovery codes, list or delete passkeys) needs `amr=mfa` and a sign-in within the last 10 minutes; otherwise 403 `reauthentication-required`.
8. **Second factors at ASVS level 2.**
   - Our own TOTP provider accepts the current step plus or minus one, and refuses a step already used (it remembers the last one).
   - A new authenticator key stays pending until a code from it verifies.
   - Recovery codes are stored as SHA-256 through a store override. The recovery-code step counts failures towards lockout and checks `CanSignInAsync`.
   - Passkeys (3b):
     - user verification is required;
     - sign-in is fully overridden: assertion, lockout and can-sign-in checks, sign-count update, then a persistent session with `amr=mfa`;
     - request options are made for no particular user (discoverable credentials), so they reveal no account.
9. **Activation codes.**
   - 12 Crockford base32 characters (60 bits), shown once as `XXXX-XXXX-XXXX`.
   - Stored as SHA-256; valid 72 hours; one live code per user.
   - Input is upper-cased and stripped of separators; 12 to 32 letters and digits are accepted, which fits the bootstrap code.
   - Redeeming sets the password, marks the code used and rotates the security stamp in one transaction, run inside the execution strategy.
   - A wrong code counts towards lockout. An unknown name, a wrong, expired or used code, and a locked account all answer `activation-code-invalid`, after the same hashing work.
10. **Passwords and abuse.**
    - Passwords:
      - 12 to 128 characters, with no composition rules;
      - must not contain the name part;
      - must not appear in a bundled list of the 10,000 most common passwords (SecLists, MIT licence, checked on download);
      - PBKDF2 with 210,000 iterations (OWASP).
    - Lockout after 5 failures for 15 minutes.
    - Every anonymous `/auth` POST is rate-limited per client IP (configurable, 20 a minute by default).
11. **Antiforgery.**
    - Header `X-XSRF-TOKEN`; `GET /auth/antiforgery` returns the token, and the client fetches a new one after sign-in.
    - An endpoint filter on the `/auth` and `/api` groups calls `IAntiforgery.ValidateRequestAsync` for every POST, PUT, PATCH and DELETE, and answers 400 `antiforgery-invalid`. The middleware alone does not stop JSON calls.
12. **Company per request.** Middleware between authentication and authorization sets `TenantContext` from the `tenant` claim. Policies:
    - `CompanyMember`: tenant claim plus MFA;
    - `CompanyAdmin`;
    - `Operator`: no tenant claim plus MFA.
13. **Data protection keys** are stored in SQL with application name `Attendance`; key encryption with Key Vault comes in Phase 9.
14. **Operators.**
    - **Bootstrap:**
      - the AppHost adds `operator-sign-in-name` (default `operator@platform`) and a generated, persisted secret `operator-activation-code` (20 or more upper-case letters and digits);
      - the migrator creates the operator only if none exists;
      - a new code is issued only when the parameter changes, so an expired code needs a deliberate rotation and is never renewed silently;
      - you read the code from the Aspire dashboard.
    - **Admin accounts:** an operator may create one only while the company has no activated admin (your decision 5); otherwise `company-has-admin`.
    - **Audit:** operator sign-ins and actions go to the insert-only `PlatformAuditEvents`; actions on a company are also written to that company's `AuditEvents`.
15. **CQRS plumbing**, first used here:
    - `ICommandHandler<TCommand, TResult>` and `IQueryHandler<TQuery, TResult>` in `Application/Messaging`.
    - A telemetry decorator on meter `Attendance.Application`.
    - Registration per feature with `AddCommandHandler<…>()`, with no assembly scanning.
    - Handlers commit through `IUnitOfWork` or the ports, and map conflicts to their outcomes.

## Endpoints

Unversioned `/auth`. Every POST, PATCH and DELETE needs the antiforgery header; anonymous POSTs are rate-limited.

| Path | Who | Does |
| --- | --- | --- |
| `GET /auth/antiforgery` | anyone | Request token |
| `GET /auth/session` | anyone | Signed in or not; user, company, roles; MFA required, enrolled, satisfied |
| `POST /auth/activate` | anyone | Sign-in name, code, new password |
| `POST /auth/sign-in` | anyone | Password step (order in choice 7) |
| `POST /auth/sign-in/authenticator`, `/auth/sign-in/recovery-code` | second step | Completes sign-in with `amr=mfa` |
| `POST /auth/sign-out` | signed in | Deletes the session |
| `POST /auth/mfa/authenticator`, `/auth/mfa/authenticator/enable` | enrolment rule or step-up | Pending key and URI; verify, enable, 10 recovery codes |
| `POST /auth/mfa/recovery-codes` | step-up | New recovery codes |
| `POST /auth/passkey/request-options`, `/auth/sign-in/passkey` (3b) | anyone | Passkey sign-in |
| `POST /auth/passkeys/creation-options`, `POST /auth/passkeys`, `GET /auth/passkeys`, `DELETE /auth/passkeys/{id}` (3b) | enrolment rule or step-up | Manage passkeys |

Versioned `/api/v1`:

| Path | Policy | Does |
| --- | --- | --- |
| `POST /platform/tenants` | Operator | Name, code, time zone (default Europe/Zurich) |
| `POST /platform/tenants/{id}/admins` | Operator | Only while the company has no activated admin; returns the code once |
| `POST /platform/tenants/{id}/suspend`, `/resume` | Operator | Sessions end within a minute |
| `GET /company/settings` | CompanyAdmin | Limit, retention, employee MFA rule, ETag |
| `PATCH /company/settings` | CompanyAdmin | `If-Match` required: 412 stale, 428 missing |

Problem codes:
- `invalid-credentials`, `account-inactive`, `company-suspended`;
- `passkey-required`, `mfa-required`, `reauthentication-required`;
- `activation-code-invalid`, `antiforgery-invalid`;
- `company-code-taken`, `sign-in-name-taken`, `company-has-admin`.

Admin actions on employees' accounts (codes, MFA reset, deactivation) come in Phase 5.

## Files (representative)

**Domain:**
- `Accounts/SignInName.cs`
- `Tenants/Tenant.cs` (`Code`, `Suspend`, `Resume`)
- `Tenants/TenantSettings.cs`

**Application:**
- `Messaging/*`
- `Accounts/IAccountDirectory.cs`, `IActivationCodes.cs`
- `Companies/ICompanyRegistry.cs`
- `Audit/IAuditLog.cs`
- `Platform/CreateCompany/`, `AddCompanyAdmin/`, `SuspendCompany/`, `ResumeCompany/`
- `Company/GetSettings/`, `UpdateSettings/`

**Infrastructure:**
- `Accounts/AttendanceUser.cs`, `AccountsDbContext.cs`, `AttendanceUserStore.cs` (hashed recovery codes)
- `Accounts/TotpTokenProvider.cs`, `ActivationCodeService.cs`, `AccountDirectory.cs`, `CommonPasswordValidator.cs`
- `Accounts/SqlTicketStore.cs`, `Accounts/Migrations/*`
- `Companies/CompanyRegistry.cs`, `Companies/CompanyDirectory.cs`
- `Audit/SqlAuditLog.cs`
- A new attendance migration for `Tenants`

**API:**
- `Auth/*`: endpoints, `AttendanceSignInManager`, claims factory, `MfaSatisfiedHandler`, policies, `CompanySessionMiddleware`, `AntiforgeryFilter`, `AuthRegistration`
- `Platform/PlatformEndpoints.cs`
- `Company/CompanySettingsEndpoints.cs`
- `Problems.cs`

**MigrationService:** both contexts, `OperatorBootstrapper.cs`.

**AppHost:** operator parameters; passkey server domain `localhost`.

**Tests:** new project `tests/Attendance.Api.Tests` (unit tests of API components).

**Packages:**
- `Microsoft.AspNetCore.Identity.EntityFrameworkCore` 11.0.0
- `Microsoft.AspNetCore.DataProtection.EntityFrameworkCore` 11.0.0
- `System.Formats.Cbor` (3b tests)

## Tests

**Unit tests:**
- `SignInName` and company code rules
- activation code format and normalisation
- the TOTP window and replay
- the common-password validator
- the MFA-required rule
- the production cookie settings (`__Host-`, Secure, HttpOnly, Strict)
- `MfaSatisfiedHandler`
- handler outcomes with fakes

**End to end** (shared AppHost; the fixture raises the rate limit and shortens the stamp interval through `CreateResourceBuilder`; the client is browser-like: its own handler with a cookie jar, the antiforgery header and `Origin`):
- **Operator bootstrap:**
  - activation with the AppHost code;
  - an enrolment-only session;
  - authenticator enrolment with an RFC 6238 test generator;
  - sign-in with password and code;
  - creating "muster" and its admin;
  - a second admin is refused with `company-has-admin`;
  - suspend and resume.
- **Company admin:**
  - activates;
  - a password-only session gets `mfa-required` on settings;
  - enrols an authenticator;
  - reads and patches the settings (ETag, If-Match, 412, 428);
  - company A's admin never sees company B.
- **MFA bypass closed:**
  - a user with a factor cannot get a session from the password alone;
  - an enrolment-only session cannot enrol after 10 minutes (clock moved through the auth time in the test) or once a factor exists;
  - sensitive management without a recent MFA sign-in answers `reauthentication-required`.
- **Second factors:**
  - the same TOTP code twice fails the second time;
  - recovery codes are hashed in the database, work once, and their failures count towards lockout.
- **Enumeration:**
  - an unknown name, a wrong password and a locked account give the same `invalid-credentials`;
  - `company-suspended` appears only after a correct password.
- **Lockout:** 5 failures lock the account.
- **Activation:** expired, used, wrong and replaced codes all fail; a new code revokes the old one.
- **Sessions:**
  - sign-out kills a copied cookie at once;
  - suspension ends sessions after the next validation;
  - `amr` survives revalidation.
- **Antiforgery:** a JSON POST and a body-less POST without the header are both refused.
- **Access:**
  - operator to company: 403;
  - company admin to platform: 403;
  - anonymous: 401.
- **Database:**
  - `AspNetUsers` has no predicate and exactly the planned grants;
  - `Tenants` has filter and both block predicates;
  - `PlatformAuditEvents` is insert-only.
- **Bootstrap:** a changed code parameter re-issues; an expired unchanged code does not.

**3b:** a software passkey authenticator in the tests (P-256, `none` attestation, CBOR, matching `Origin`):
- an admin enrols a passkey;
- signs in with it alone (`amr=mfa`);
- a password sign-in then answers `passkey-required`;
- deleting a passkey needs step-up.

**Architecture:** Application still references neither EF Core nor ASP.NET Core.

## Steps

**3a:**
1. Branch `phase-3a-accounts`; packages.
2. Domain rules and unit tests.
3. Messaging plumbing, ports and handlers with unit tests.
4. Infrastructure:
   - the accounts context and migration (grants, role seed, FK);
   - the attendance migration for `Tenants`;
   - the store override, TOTP provider, activation codes, ticket store, registries and audit log;
   - the password validator.
5. Migrator and operator bootstrap; AppHost parameters.
6. API:
   - Identity and cookies per environment;
   - the sign-in manager overrides, claims, policies, middleware;
   - antiforgery filter, rate limiting, data protection;
   - the endpoints.
7. Tests; Release build with 0 warnings; all tests; `aspire run` walkthrough with a real authenticator app.
8. Independent review of the auth code by a separate agent; fix what it finds.
9. Update `CLAUDE.md` (two contexts, `--context`, cookie rule, sessions), the README, the threat model, spec sections 4 to 6 and 9, and the summary page.
10. Pull request #4; merge when CI is green; report.

**3b:**
1. Passkey options, enrolment and sign-in overrides.
2. The software-authenticator tests and the review.
3. Pull request #5; merge when green; report the gate.

## Verification

- `dotnet build -c Release --no-incremental`: 0 warnings, 0 errors.
- `dotnet test --solution Attendance.slnx -c Release`: all suites pass.
- `aspire run`:
  - the migrator seeds the operator;
  - the dashboard's code activates it;
  - a real authenticator app enrols;
  - `/health` is healthy.
- CI is green on both pull requests.

## Not in this phase

- **Phase 4:** clocking.
- **Phase 5:**
  - employees, teams and CSV import;
  - admin account actions (FR-02 to FR-04, FR-22);
  - the audit query endpoint;
  - the cleanup of expired sessions.
- **Phase 7:** the React screens.
- **Phase 8:**
  - the breached-password service;
  - the sign-in load test and PBKDF2 cost at the morning rush;
  - break-glass access and recovering a company that lost all its admins.
- **Phase 9:**
  - forwarded headers behind Azure ingress;
  - Key Vault for data protection keys;
  - the production passkey domain;
  - running migrations as a job, with an identity that maps to `dbo`.
