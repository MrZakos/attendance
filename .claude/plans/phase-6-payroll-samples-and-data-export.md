<!-- Approved by the owner in Claude Code plan mode on 2026-12-02. Copied unchanged. -->

# Phase 6, trimmed to the core: payroll dummies and one person's data export

## Context

The spec's Phase 6 had four parts, covering FR-16, FR-17, FR-19 and FR-20:
- month lock and reopen;
- a streamed CSV and XLSX export;
- the retention purge job;
- one person's data export.

Your decisions shrink it:
- **2026-12-02, earlier:** no real payroll. Lock, reopen and export become dummy endpoints with fixed sample answers: nothing is stored, no month is locked, and corrections are never blocked.
- **2026-12-02, today:**
  - no retention purge;
  - no export and deletion of a company's data at contract end;
  - one person's export is a single JSON file;
  - focus on the core and complete the project.

So Phase 6 becomes two small PRs, then Phase 7, the React front end. An independent design agent checked this plan against the code, and its ten corrections are folded in.

## Step 0: merge PR #23

CI is green on 6e3cba1 (run 46885276958).
1. Add the CI line to the PR text.
2. Squash-merge and delete the branch in one `&&` chain.
3. Pull main.
4. Update the memory for #22 and #23.

## PR 1 (6a): payroll endpoints as dummies, plus the documentation

All routes are under `/api/v1`, for company admins only (`Policies.CompanyAdmin`), with the tag "Payroll". Every OpenAPI description says "Sample answer: nothing is stored".

| Endpoint | Answer |
|---|---|
| `GET /months?year=2026` | 200 with the twelve months, each `{ month: "2026-01", status: "Open" }` |
| `POST /months/2026-11/lock` | 200 `{ month, status: "Locked" }`. Nothing is stored, so the list still says Open |
| `POST /months/2026-11/reopen` with `{ reason }` | 200 `{ month, status: "Open" }`; 400 `reason` under the correction reason rule (missing, over 500 characters, or containing a line break) |
| `GET /months/2026-11/export?format=csv` or `xlsx` | A download named `payroll-sample-2026-11.csv` or `.xlsx` |

**Bad values:**
- `year` is bound as an `int`. A value outside 2000 to 2999, the audit query's bounds, gets 400 `year`.
- `month` must be exactly `yyyy-MM` within those years, or it gets 400 `month`. There is no route regex, so a bad month never turns into a 404.
- Any `format` other than `csv` or `xlsx` gets 400 `format`.

**The sample table:**
- It is generated per month, and the same month always gives the same rows.
- Two obviously fake employees: SAMPLE-001 "Anna Muster" and SAMPLE-002 "Beat Beispiel".
- It covers the first three weekdays of the month, with a `shift` row per shift and a `day` total row per employee and day.
- Columns: kind, personnel number, display name, date, start and end (company-local time), hours with two decimals, flags.
- CSV is UTF-8 with a BOM, CRLF line ends, RFC 4180 quoting and invariant number formatting.
- XLSX is the same table on one sheet, with text cells as strings and hours as numbers formatted `0.00`.

**No audit rows**, because nothing happens.

**XLSX writer:** DocumentFormat.OpenXml 3.5.1 (MIT, the spec's choice), added to `Directory.Packages.props` and the API project. Run `dotnet list package --vulnerable --include-transitive`.

**Files.** Everything new is in `src/Attendance.Api/Payroll/`, with no handlers, since there is no state and no rule:
- `PayrollEndpoints.cs` (`MapPayrollEndpoints`);
- `PayrollMonths.cs` (parse; the year bounds from `ListAuditEventsHandler.EarliestDay` and `LatestDay`);
- `PayrollMonthStatus.cs`, `PayrollMonthResponse.cs`, `ReopenMonthRequest.cs`;
- `PayrollSample.cs` (with `PayrollRow`), `PayrollCsv.cs`, `PayrollXlsx.cs`.

Changed files:
- `Program.cs` (`api.MapPayrollEndpoints()`);
- `Json/ApiJsonContext.cs`;
- `Attendance.Api.csproj` and `Directory.Packages.props`;
- `docs/openapi/v1.json`, regenerated.

Reused: `CorrectionSteps.Reason` and `ReasonMissing()`, and `Problems.InvalidField` and `InvalidValue`.

**Unit tests** (`tests/Attendance.Api.Tests`):

| Test | Checks |
|---|---|
| `PayrollMonthsTests` | the bounds, `2026-1`, `2026-13`, spaces |
| `PayrollSampleTests` | months that start on a Saturday, Sunday and Monday; each day row equals the sum of its shift rows; the same month gives the same rows |
| `PayrollCsvTests` | the BOM, CRLF, quoting, `8.50` under the de-CH culture |
| `PayrollXlsxTests` | `OpenXmlValidator` finds nothing; cells are typed |
| `ApiJsonContextTests` | covers the Payroll area |

**End-to-end tests** (`PayrollTests`):
- twelve Open months;
- lock answers Locked, and the list still says Open;
- reopen with and without a valid reason;
- 400 for a bad year, month and format;
- the CSV's bytes and headers;
- the XLSX starts with `PK`;
- a manager and an employee get 403;
- the number of audit rows does not change.

## PR 2 (6b): one person's data export

The route is `GET /api/v1/employees/{id}/data-export`, for company admins only.
- **The answer:** 200 `application/json` as a download named `employee-data-<personnel number with / as _>-<company-local date>.json`, with `Cache-Control: no-store`.
- **404** for an id outside the company, as `GET /employees/{id}` answers.
- **Deactivated employees** can be exported.

**What the file holds:**
- `exportedAt` and the company's time zone.
- **The employee:** personnel number, display name, sign-in name, status, activated, active, team, and the teams they manage.
- **The account:**
  - roles, whether two-step sign-in is on, whether an authenticator exists, recovery codes left, lockout end and failed sign-ins;
  - passkeys (name, created);
  - sessions (signed in, expires);
  - activation codes (created, expires, used, revoked).
- **Every shift exactly as the app's shift history shows it to the employee** (`ShiftHistoryViews.Response`): the shift, its clock events, and its corrections with the corrector's name. Manual times read "manual".
- **Audit events:**
  - Events about the person (their employee record, account or shifts) go in full. The actor shows as "self", a display name or the system actor.
  - Events they performed on other people keep only the time and the action.

**Never in the file:**
- the password hash, and the security and concurrency stamps;
- every token value: the authenticator key, recovery codes, the pending key and the last step;
- passkey credential ids and keys;
- session keys and tickets;
- activation code hashes;
- the time provider's raw reply;
- stored idempotency answers;
- row versions.

**Rules:**
- **Built in memory, then sent.** The answer is a complete file or an error, never a cut-off stream. Thirty years of one person's records come to about 12 to 22 MB.
- **Audited.** A new action, `employee.data-exported`, has the admin as actor, the employee as entity, and the counts as data. It is written after every read has succeeded and before the answer, so no data leaves unaudited.
- **Not one consistent snapshot.** A clock-in that races the export may be missing. Clock events whose shift was not read are dropped.

**Files:**
- **Application, `Employees/ExportEmployeeData/`:**
  - `ExportEmployeeDataCommand(Company, Admin, Employee)` and `ExportEmployeeDataHandler` (an `ICommandHandler`);
  - the results `EmployeeDataExported` and `EmployeeDataExportNotFound`;
  - `EmployeeDataExport` and `ExportedAuditEvent`;
  - the port `IEmployeeDataReads`: one person's clock events, corrections and audit events.
- **Infrastructure:**
  - `Employees/EfEmployeeDataReads.cs`. The audit read passes the person's entities as one JSON parameter (`EF.Parameter(entities).Contains(...)`), because 7,500 shift entities would break SQL Server's limit of 2,100 parameters.
  - `Accounts/AccountDirectory.cs` gets `ExportAsync(TenantId, UserId)`, which returns `AccountExport?` and filters on the company first.
- **API:**
  - the route in `Employees/EmployeeEndpoints.cs`;
  - `EmployeeDataExportResponse` and its parts;
  - `DataExportViews` (the mapping and the file name);
  - `ApiJsonContext`;
  - `docs/openapi/v1.json`, regenerated.
- **Reused:** `EmployeeReader.FindAsync`, `IAttendanceReads.ShiftsAsync` over the whole date range, `ITeamDirectory.ListAsync`, `IAccountDirectory.DescribeAsync`, `IAuditLog`, `EmployeeAudit.Entry` and `ShiftHistoryViews.Response`.

**Unit tests:**
- `Attendance.Application.Tests`, with a new `FakeEmployeeDataReads` and `ExportAsync` added to `FakeAccountDirectory`:
  - not found writes no audit row;
  - a failing read writes no audit row;
  - a successful export is audited exactly once;
  - the actor labels;
  - actions on other people are cut to time and action;
  - clock events and corrections join their shifts;
  - teams are named.
- `Attendance.Api.Tests`: the file name for `HR/7`.

**End-to-end tests:**
- `EmployeeDataExportTests`, in the `SerialClocking` collection:
  - the contents, the headers and one audit row;
  - no secret in the body. The test compares the file with the values read from SQL, the test's authenticator key, recovery codes, session key, code hash, passkey credential id and the provider's reply;
  - a manager's correction of a colleague is cut to time and action;
  - a deactivated employee can be exported;
  - 2,500 inserted shifts come back in one answer.
- `CrossCompanyTests` gets the new route.

## Documentation (in PR 1, so the decisions are recorded first)

**Spec doc** (sections 1, 4, 6, 7 and 8, as its change log promised). Block ids, for the edit:
- **Scope:**
  - `.41370`: "an admin hands a locked month to payroll";
  - `.41862`: the v1 scope;
  - `.42503`: the admin role;
  - `.73`: the stale "implementation waits for your go-ahead".
- **Requirements:**
  - FR-16 `.44621` and FR-17 `.44719` become dummies with sample answers;
  - FR-18 `.44820`: "locks, exports" becomes "data exports";
  - FR-19 `.44934` is dropped;
  - FR-20 `.45050` becomes one person's export as a JSON file, with no contract-end export or deletion;
  - the rule `.45860` "A locked month is read-only".
- **Data:**
  - the `MonthLocks` row (`.55345`) is removed;
  - `RetentionYears` `.54418` is stored but has no effect;
  - the RowVersion line `.56693` and the lock-race line `.56808`;
  - evidence `.56997`: nothing deletes it.
- **Security, jobs and API:**
  - least privilege `.13231`: no purge user;
  - the `month-locked` code is removed from `.15384`;
  - the worker runs two jobs (`.59070`), and the purge row in `.59165` is removed;
  - the endpoint notes `.61727`, `.61825`, `.61959`, `.61597` and `.62016`.
- **Phases:**
  - the P6 tasks `.64248`;
  - the P6 gate `.64350`: "FR-20's one-person export passes end to end; the payroll dummies answer with their documented shapes";
  - the P9 gate `.65159`: "The customer signs off a month of timesheets".
- **Tests:** `.19156`, the dropped cases `.20684` and `.20631`, and the streaming line `.21239`.
- **Swiss compliance `.47522`:** with no purge, records stay at least five years.
- **Change log:** `.83533` is marked done, plus three new dated rows: no purge; no contract-end deletion; the export as JSON.

**Repo:**
- **README:** the phase row, the status paragraph and the Outstanding rows.
- **DECISIONS.md:** the dated rows, the limitations below, and the rule that the export shows what the app shows.
- **CLAUDE.md:** payroll dummy notes and the data-export rules (what is never exported).
- **`docs/threat-model.md`:** the data export as a disclosure path (admin only, audited, no secrets), and records kept because there is no purge.
- **`docs/claude-code.md`:** rows for #22, #23 and the Phase 6 PRs.
- **`.claude/plans/`:** this plan and its index; `.claude/memory/project-memory.md`.

**After merging:** the summary page (version 8) and the session memory.

## Accepted limitations (recorded in DECISIONS.md and the README)

- **No retention purge.** Records are kept, and `RetentionYears` is stored with no effect.
- **No contract-end export or deletion** of a company's data. If it is needed, it is done by hand in the database.
- **No real month lock and no real payroll export.**
- **Admins cannot be exported,** because they have no employee record.
- **Past manager assignments are not in the export,** only the current ones.
- **The export's audit read scans all of the company's audit rows.** For the pilot that takes seconds. A very large company with decades of records could pass the 30-second limit; the fix would be two indexes in one migration.

## Verification

For each PR:
1. `dotnet build -c Release` with 0 warnings.
2. The unit suites.
3. gitleaks.
4. The OpenAPI contract test, after regenerating with `ATTENDANCE_WRITE_OPENAPI=1`.
5. CI runs the end-to-end suite.
6. An independent review agent, round after round, until nothing above minor remains.
7. Squash-merge after green CI.

The local `aspire run` walkthrough still waits until the machine has memory free.

## After Phase 6

Phase 7, the React front end, gets its own plan next. Phases 8 and 9 are trimmed with you when we reach them.
