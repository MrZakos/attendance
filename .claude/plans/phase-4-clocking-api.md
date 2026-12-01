<!-- Approved by the owner in Claude Code plan mode on 2026-12-01. Copied unchanged except for redacted references to another private repository. -->

# Phase 4: Clocking API v1

## Context

Phases 0 to 3 are merged; the last is PR #5 at `7cbbafe`. You chose to plan Phase 4 on 2026-12-01.

Phase 4 (spec section 7) covers versioned route groups; clock-in, clock-out, status and timesheet; Problem Details; the OpenAPI document; idempotency; and rate limits. It is done when FR-05 to FR-11 pass end to end and the OpenAPI document is published for the frontend.

**Your decision (2026-12-01):** Phase 4 also includes a basic "add one employee" for company admins, so you can try the whole flow yourself:
1. The operator creates a company.
2. The admin adds an employee.
3. The employee activates the account and clocks in.

CSV import, teams, managers and editing stay in Phase 5.

**Reused:**
- **Domain:**
  - `Shift.Open` and `Shift.Close`, including the 14-hour rule and `FlagIfOpenLongerThan`.
  - `ClockEvent`, which already carries the provider's evidence.
- **Application:**
  - `ITrustedClock`: two providers that agree outrank the server clock.
  - `IIdempotencyStore`: claim, staged completion, release.
  - `IUnitOfWork`, `IAuditLog`, `ICompanyRegistry`, and the command and query handlers.
- **SQL:**
  - the one-open-shift index;
  - insert-only clock and audit events;
  - `UX_Employees_PersonnelNumber`.

**Missing:**
- a link from an account to its employee;
- the time sources wired into the API;
- idempotency handling in the API;
- a fake time source for end-to-end tests;
- per-user rate limits.

Phase 4 ships as **two pull requests**, each reviewed by an independent agent and merged when CI is green:
- **4a:** employees and the shared groundwork.
- **4b:** clocking. The gate is met after 4b.

## Design choices, named before code

1. **Employee link.**
   - `Employees.UserId` becomes a required column with a unique index, as spec section 4 already lists.
   - An accounts migration adds the foreign key `Employees(TenantId, UserId)` → `AspNetUsers(TenantId, Id)`, backed by an unfiltered unique index on `AspNetUsers(TenantId, Id)`. This is the database's proof that an account and its employee belong to the same company.
2. **Who may clock.** Any signed-in company member with MFA satisfied, if an employee row exists for them:
   - 403 `not-an-employee` when there is no row;
   - 403 `employee-inactive` when it is deactivated.

   So a company admin who is also an employee can clock, and an admin alone cannot.
3. **Add one employee:** `POST /api/v1/employees`, for CompanyAdmin.
   - **Input:** personnel number, display name, and the name before `@`.
   - **Answer:** 201 with the sign-in name and the one-time activation code, sent with `Cache-Control: no-store`.
   - **Steps:**
     1. Check the personnel number first, so a conflict leaves no orphan account.
     2. Under the company account lock, create the account, or re-issue the code of a not-yet-activated employee account.
     3. Insert the employee row.
   - **Retries:** a retry finishes a half-done add.
   - **No idempotency key:** a stored reply would keep the plaintext code for 48 hours.
   - **Errors:** 409 `personnel-number-taken` and 409 `sign-in-name-taken`.
4. **Clock-in, in this order:**
   1. Read the employee and the open shift in one compiled query. A 403 here is never stored.
   2. Claim the `Idempotency-Key`:
      - a replay returns the stored bytes;
      - in progress gives 409 `request-in-progress` with `Retry-After: 1`;
      - another action with the same key gives 422.
   3. Read the company's zone and limit from HybridCache. Only these settings are cached, for 60 s, and invalidated on change.
   4. Ask `ITrustedClock` for the time, with no transaction open.
      - If no source answers: release the key, audit `clock.refused` with the receipt time labelled as not an attendance time, and answer 503 with `Retry-After: 5`.
   5. Decide by the trusted time:
      - an open shift within the limit gives a stored 409 `already-clocked-in`;
      - one past the limit is flagged, and the new shift opens in the same save.
   6. Save once: shift, clock event with evidence and server skew, audit `clock.in`, and the staged 201.
      - A race lost on the unique index gives a stored 409.
      - Once a time is stamped, the save ignores client disconnects.
5. **Clock-out** acts on the employee's latest shift that is not voided:
   - closes it, with audit `clock.out`, and answers 200 with the duration;
   - past the limit: flags it, audits `clock.out-refused`, writes no clock event, and answers a stored 409 `clock-out-past-limit` (FR-12);
   - no shift: a stored 409 `not-clocked-in`;
   - a concurrent change: a released 409 `concurrent-change`.
6. **Stored answers replay byte for byte.** The answer body is serialised before the save, with source-generated JSON, through an Application port the API implements.
   - **Stored:** 200, 201, and the 409 answers listed above.
   - **Released:** 400, 403, 422, 429, 503 and the retryable 409 answers.
7. **Status:** in or out, since when, the open shift, and flagged shifts.
8. **Timesheet:** `from` and `to` as local dates, at most 31 days.
   - Every day is listed, with its shifts and a daily total, plus the period total.
   - Open and flagged shifts have no duration and count toward no total.
   - Durations are whole seconds, truncated; totals are their sum. The spec gets this rule so the Phase 6 export matches.
9. **Rate limits:**
   - per user and per company, on clock actions only, both configurable;
   - over the limit: 429 `rate-limited` with `Retry-After`.
10. **Problem codes everywhere.** Framework answers also carry a stable `code`: validation 400, 401, 403 and 404.
11. **Time sources:** the API registers time.now first and time.foo as the fallback, with their real addresses. Tests override them.
12. **OpenAPI:**
    - `docs/openapi/v1.json` is committed.
    - An end-to-end test compares it with the live `/openapi/v1.json`, so drift fails CI. `ATTENDANCE_WRITE_OPENAPI=1` rewrites it.
    - The `servers` entry is cleared, since it holds a random port.
    - Generating the document at build time is not possible here, because it needs the database at startup.
13. **Clock event skew:** clock events store the server skew from now on. The table is insert-only, so it can never be filled in later.

## Endpoints

| Path | Who | Does |
| --- | --- | --- |
| `POST /api/v1/employees` | CompanyAdmin | Adds one employee and returns the activation code once (4a) |
| `POST /api/v1/me/clock-in` | Employee row | 201 shift; 409; 503 with `Retry-After: 5` (4b) |
| `POST /api/v1/me/clock-out` | Employee row | 200 closed shift with duration; 409 (4b) |
| `GET /api/v1/me/status` | Employee row | In or out, since when, flagged shifts (4b) |
| `GET /api/v1/me/timesheet?from&to` | Employee row | Days, shifts, totals; at most 31 days (4b) |

**Problem codes:**

| Status | Codes |
| --- | --- |
| 400 | `invalid-request`, `idempotency-key-required` |
| 403 | `not-an-employee`, `employee-inactive` |
| 409 | `already-clocked-in`, `not-clocked-in`, `clock-out-past-limit`, `clock-out-before-clock-in`, `request-in-progress`, `concurrent-change`, `personnel-number-taken`, `sign-in-name-taken` |
| 422 | `idempotency-key-reused` |
| 429 | `rate-limited` |
| 503 | `time-source-unavailable` |

## Files (representative)

- **Domain:**
  - `Employees/Employee.cs`: add `UserId`.
  - `Shifts/ClockEvent.cs`: add `ServerSkew`.
- **Application:**
  - `Clocking/` holds the ports `IClockingStore`, `IAttendanceReads`, `IClockSettings` and `IClockAnswers`, plus `ClockIn/`, `ClockOut/`, `GetStatus/` and `GetTimesheet/`, with results one per file.
  - `Employees/AddEmployee/` and `Employees/IEmployeeRoster.cs`.
  - `Accounts/IAccountDirectory.cs`: employee accounts.
- **Infrastructure:**
  - `Clocking/EfClockingStore.cs` (compiled queries), `EfAttendanceReads.cs` (no-tracking), `CachedClockSettings.cs`;
  - `Employees/EfEmployeeRoster.cs`;
  - `AccountDirectory`, `AccountsMigrations` (the foreign key), and `CompanyRegistry` (cache invalidation);
  - migrations for both contexts.
- **API:**
  - `Clocking/ClockingEndpoints.cs` and its DTOs;
  - `Employees/EmployeeEndpoints.cs`;
  - `Json/ApiJsonContext.cs`, `RateLimiting/*`, `Problems.cs`;
  - `Program.cs`: time sources, `AddValidation`, the limiter and the OpenAPI transformer.
- **Packages:** `Microsoft.Extensions.Caching.Hybrid` 11.0.1.
- **Tests:**
  - `tests/Attendance.EndToEnd.Tests/FakeTimeSources.cs`: Kestrel serves both providers' paths. By default it gives the real Zurich time; per provider, a test can script an instant, an offset, a delay or a failure.
  - `BrowserClient` gets an Idempotency-Key parameter.
  - People helpers go through the new employee endpoint.

## Tests

**Unit tests:**
- every stored and released branch of clock-in and clock-out;
- a replay skips the time call;
- a refusal releases the key and is audited;
- flagging at clock-in;
- timesheet ranges and totals;
- every add-employee branch;
- limiter partitions and Idempotency-Key parsing;
- every DTO is in the JSON context.

**End to end.** Every clocking test joins one non-parallel collection, because the fake providers are shared.
- **FR-05 to FR-07:** a time sent by the client is ignored, and the document shows no request body.
- **FR-08:**
  - the same key twice gives identical bytes;
  - five parallel calls with one key make one shift;
  - two keys in parallel give one 201 and one 409;
  - a clock-in key used for clock-out gives 422;
  - a missing key gives 400.
- **FR-09:**
  - a slow primary means time.foo is stored;
  - both providers failing gives 503, writes nothing, is audited, and the same key succeeds afterwards;
  - a wrong offset falls back to the other provider.
- **FR-10 and FR-11:** status and timesheet by day, week and month, with totals.
- **DST:** the provider-time cases for 2026 and 2027, both providers scripted alike. A provider claiming the skipped 02:30 is rejected.
- **FR-12:** a shift past the limit is flagged at the next clock-in, and a clock-out past the limit is refused and leaves the shift flagged.
- **Redis:** with Redis stopped, clocking still works.
- **Rate limits:** a per-user 429.
- **Employees:**
  - an admin adds an employee, who activates and clocks;
  - a half-done add completes, and its old code stops working;
  - personnel number and sign-in name conflicts;
  - an admin without an employee row gets 403.
- **OpenAPI:** the snapshot matches.

**Architecture:** Application still references neither EF Core nor ASP.NET Core.

## Steps

**4a, employees and groundwork:**
1. Branch `phase-4a-employees`.
2. Migrations: `Employees.UserId`, `ClockEvents.ServerSkewTicks`, the cross-context foreign key.
3. The add-employee handler and endpoint.
4. Time sources wired into the API.
5. The JSON context, problem codes and OpenAPI snapshot.
6. Unit and end-to-end tests, then the review agent.
7. Docs; PR, merge when green.

**4b, clocking:**
1. Branch `phase-4b-clocking`.
2. Ports, handlers and compiled queries.
3. Idempotency in the endpoints.
4. Rate limits.
5. The fake time sources and the full end-to-end list.
6. An `aspire run` walkthrough against the real providers.
7. The review agent.
8. Docs: CLAUDE.md, README, threat model, spec decision log, summary page.
9. PR, merge when green; report the gate.

## Verification

- `dotnet build -c Release --no-incremental`: 0 warnings, 0 errors.
- Every unit suite and the end-to-end suite pass; CI is green on both PRs; gitleaks passes locally before each push.
- `aspire run` walkthrough with the real time.now:
  1. operator, company, admin;
  2. add an employee;
  3. the employee activates, signs in, clocks in, checks status, clocks out and reads the timesheet;
  4. the shift shows `time.now` as its source.

## Risks and notes

- **Capacity:** the free providers can't carry the target of 200 clock actions per second; time.foo allows 120 requests per minute per IP. Sharing one provider reading across actions at shift change is Phase 8 work. Phase 4 calls the provider once per action.
- **Stale settings:** company settings may be up to 60 s stale on other API replicas.
- **Slower test runs:** clocking end-to-end tests run one at a time, which slows CI. Every future clocking test must join that collection; CLAUDE.md will say so.
- **Save order:** if EF saves the new shift before the flag on the old one, the flag commits first. Either order is correct, and a test pins the outcome.

## Not in this phase

- **Phase 5:**
  - the sweep that flags missing clock-outs;
  - CSV import, teams, managers, editing and deactivating employees;
  - manual shifts and corrections, including manual times in the DST hours;
  - presence and team timesheets;
  - the audit query endpoint.
- **Phase 6:** month locks and exports.
- **Phase 7:** the React screens, whose client types come from `docs/openapi/v1.json`.
- **Phase 8:** sharing provider readings at shift change, and load tests.
