# Demo accounts: one ready-made user per role

## Context

On 2026-12-01 you asked for a default user per role, listed in the GitHub README. Your answers:

- they exist locally **and in deployed production**, because the system will be presented as a DEMO POC;
- the passwords are fixed and written in the README;
- the roles that must use a second step get a fixed demo authenticator key, also in the README.

This is one pull request, after 5c-3 (merged as #14) and before 5c-4.

An independent planning agent reviewed my first design. It found four problems, all fixed below:

- my passwords broke the password rules;
- reusing the existing handlers would stop the migrator from starting;
- giving the real operator demo credentials could leave a back door after switch-off;
- the repair step missed ways visitors could lock others out.

## What exists after `aspire run` and after every deployment

| Role | Sign-in name | Password | Authenticator key | Scope |
| --- | --- | --- | --- | --- |
| Operator | `demo@platform` | `Platform-Tour-2026` | `DEMOOPERATORDEMOOPERATORDEMOOPER` | the whole platform |
| Company admin | `admin@demo` | `Company-Tour-2026` | `DEMOADMINDEMOADMINDEMOADMINDEMOA` | Demo AG |
| Manager | `manager@demo` | `Team-Tour-2026` | `DEMOMANAGERDEMOMANAGERDEMOMANAGE` | manages "Demo team" |
| Employee | `employee@demo` | `Staff-Tour-2026` | none (employee MFA is off) | member of "Demo team" |

- **Company:** "Demo AG", code `demo`, Europe/Zurich, default settings.
- **Team:** "Demo team".
- **Employees:** DEMO-001 is the manager and DEMO-002 the employee, both in the team.
- **The real operator is not touched.** It stays as today (`operator@platform`, activated with the dashboard's `operator-activation-code`), so switching the demo off leaves no back door.
- **Passwords:** none contains its own sign-in name, which the password rules forbid. Each has at least 12 characters.
- **Authenticator keys:** each is 32 Base32 letters (20 bytes), so it fits any authenticator app.
- **The README** gives each key and its `otpauth://` link.

## Design

### Where it runs
- `src/Attendance.Infrastructure/Demo/`:
  - `DemoCredentials` holds the values above;
  - `DemoAccounts` has `EnsureAsync` and `RetireAsync`.
  - It sits in Infrastructure because it needs internal account helpers (`AccountLocks`, `ActivationCodeService`) and must run from the migrator and from tests.
- **Ports, not Application handlers:** adding `AddApplication()` to the migrator fails its startup validation, because the clocking services are registered only in the API.
- **Company scope:** each company-scoped step runs in a new service scope with `TenantContext.Set(demo company)`, and resolves `IEmployeeRoster` and `ITeamDirectory` there. The migrator's owner login is exempt from row-level security, so the explicit company id and the query filters keep every step inside Demo AG.
- **`DatabaseMigrator`:** after the operator step it calls `EnsureAsync` when `Demo:Enabled` is true, otherwise `RetireAsync`.
- **`OperatorBootstrapper`:** ignores `demo@platform` when it checks whether an operator exists. The configured operator must not be named `demo@platform`.
- **AppHost:** a new parameter `demo-accounts`, default `true` with `publishValueAsDefault: true`, so it is on locally and in deployments. It is passed to the migrator as `Demo__Enabled`.

### `EnsureAsync`: create what is missing, then repair drift
- **Creation:**
  - the company with a fixed `TenantId` via `ICompanyRegistry.TryAddAsync`;
  - the team with a fixed `TeamId`;
  - the admin account (`AccountDirectory.CreateAsync`), the employee accounts (`ProvideEmployeeAccountAsync`) and the employee rows (`IEmployeeRoster.AddAsync`);
  - the demo operator (`CreateAsync`, no company).
  - The migrator fails loudly if the code `demo` already belongs to another company.
- **Repair covers exactly what the README promises:**
  - the company is active with default settings;
  - all four accounts are active and not locked out, and have the documented password;
  - admin, manager and operator have the documented key with two-step sign-in on;
  - the employee has no second factor;
  - both employees are active and in the team;
  - the manager is the team's manager, followed by `SyncManagerRolesAsync`.

  Names, other data and anything visitors add stay as they are.
- **Repair rules** (from the agent's review):
  - **Change only what has drifted:**
    - the password is checked with `PasswordHasher.VerifyHashedPassword`, not `CheckPasswordAsync`, which can rehash;
    - two-step sign-in is turned on only when it is off, since turning it on rotates the stamp even when it is already on;
    - so a run with nothing to fix changes nothing: no audit, no stamp change, open sessions survive.
  - **Passwords:**
    - a company account whose password no longer verifies goes through `ResetPasswordAsync` under the company lock (it revokes codes, clears lockout, ends sessions), then `RedeemAsync` with the documented password, outside the lock;
    - the same rule performs the first activation;
    - the operator has no company, so it gets `IssueAsync` plus `RedeemAsync`.
  - **Authenticator keys** are written through the user store on a freshly loaded user. The last used TOTP step is kept, so a code already used cannot be used again. A concurrency failure from a racing sign-in is retried up to 3 times.
  - **Transactions:** nothing that opens its own transaction runs inside the company lock. Every step checks before it acts, since the execution strategy may run it again.
- **Audit:** a new system actor, `AuditActors.System("demo-accounts")`, never the demo admin or operator. Events are `demo.company-created` and `demo.account-restored` (what was repaired), written only when something changed.

### `RetireAsync`: `demo-accounts=false` switches the demo off
- It deactivates the three company accounts (`SetActiveAsync(false)`, which deletes their sessions) and suspends Demo AG.
- It deactivates `demo@platform` and deletes its sessions.
- An inactive account cannot sign in by password, authenticator, recovery code or passkey. No public credential keeps working, and the real operator is untouched.
- Turning the switch back on repairs everything.

### Secret scan
`.gitleaks.toml` extends the default rules and allowlists exactly these eight values with anchored patterns, so CI's secret scan still catches anything else.

## Documentation
- **README:**
  - a "Demo accounts" section: the table, the `otpauth://` links and a warning that anyone with the README can sign in;
  - one person per account at a time: two people within 30 seconds refuse each other's codes, and failed codes count towards the 15-minute lockout;
  - how to restore the demo: re-run the migrations job, or `aspire run`;
  - how to switch it off;
  - a line in "Run locally", and an "Outstanding" row: switch the demo off before real customers.
- **DECISIONS.md:** your decision, the design choices (separate demo operator, repair, retire), and the limitation (public credentials while on).
- **Threat model:** public demo credentials; the demo operator can create, suspend and resume any company, so never switch the demo on where real companies live.
- **CLAUDE.md:** a Demo section, plus two Phase 9 notes:
  - set `demo-accounts` per environment;
  - once authenticator keys are stored encrypted (Phase 9), the migrator needs the API's data-protection setup to write the demo keys.
- **`.claude/plans/`:** this plan. **`docs/claude-code.md`:** the PR #14 review row and this PR's row.

## Tests
- **Unit (Infrastructure.Tests):** each demo password passes the real password validators for its own sign-in name, and each key decodes to 20 bytes.
- **End to end:** the fixture keeps the default (`demo-accounts` on), so the real AppHost to migrator wiring is tested. The configured operator's activation-by-code path stays as it is. A new `DemoAccountTests` class runs in order:
  1. **Sign in with the README values:** all four accounts sign in through the gateway, with authenticator codes computed from the documented keys. The README must contain every sign-in name, password, key and `otpauth://` link, and `.gitleaks.toml` must list every value.
  2. **Break the demo through the API, as visitors could:**
     - the admin resets the manager's password and authenticator, deactivates the employee, clears the team's managers and turns employee MFA on;
     - the employee enrols an authenticator;
     - the demo operator suspends Demo AG;
     - five wrong passwords lock the admin.

     Then `EnsureAsync` runs in-process. All four sign in with the README values again, and the code from the admin's reset is refused.
  3. **Run `EnsureAsync` again:** no new audit rows, unchanged stamps, and a session opened before it still works.
  4. **`RetireAsync`:** all four are refused and their sessions are gone. Then `EnsureAsync`: all four work again.

  A helper waits for an unused 30-second authenticator step between sign-ins to the same account.

## Files
- **New:**
  - `src/Attendance.Infrastructure/Demo/DemoCredentials.cs`, `DemoAccounts.cs`, `DemoRegistration.cs`;
  - `src/Attendance.MigrationService/DemoOptions.cs`;
  - `.gitleaks.toml`;
  - `tests/Attendance.Infrastructure.Tests/DemoCredentialTests.cs`;
  - `tests/Attendance.EndToEnd.Tests/DemoAccountTests.cs`.
- **Changed:**
  - `src/Attendance.Application/Audit/AuditActors.cs` (system actor);
  - `src/Attendance.MigrationService/DatabaseMigrator.cs`, `MigrationRegistration.cs`, `OperatorBootstrapper.cs`;
  - `src/Attendance.AppHost/Program.cs`;
  - README, DECISIONS.md, `docs/threat-model.md`, CLAUDE.md, `docs/claude-code.md`, `.claude/plans/`.
- **Reused:**
  - `AccountDirectory`: CreateAsync, ProvideEmployeeAccountAsync, ResetPasswordAsync, SetActiveAsync, UnderCompanyLockAsync, SyncManagerRolesAsync;
  - `ActivationCodeService`: IssueAsync, RedeemAsync;
  - `ICompanyRegistry` (TryAddAsync, ChangeAsync), `IEmployeeRoster`, `ITeamDirectory`;
  - `Totp.AuthenticatorUri`, `Base32`.
- No database migration and no API change.

## Verification
- `dotnet build -c Release` with 0 warnings, the unit suites, and `gitleaks git .` locally (the allowlist must hold).
- CI runs the end-to-end suite with the demo on. Independent review agent, then merge.
- The full local `aspire run` walkthrough after 5e signs in with the README values in a browser and an authenticator app.

## Risks
- **Anyone with the README can sign in to a deployment while the demo is on.** The demo operator can create, suspend and resume any company. Use it only on a deployment with demo data; the README and the readiness table say to switch it off before real customers.
- **Visitors can change or break the demo.** Re-running the migrations job restores it; nothing restores it automatically while running.
- **A crowd signing in as one demo account** refuses each other's codes and can lock it for 15 minutes. The README asks for one person per account at a time.
