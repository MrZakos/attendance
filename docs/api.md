# API

Business endpoints are versioned under `/api/v1`; sign-in lives under `/auth`. The full contract is [`docs/openapi/v1.json`](openapi/v1.json), and a test fails when the code and that file differ.

| Area | Endpoints | Who |
| --- | --- | --- |
| Sign-in and factors | `GET /auth/antiforgery`, `GET /auth/session`, `GET /auth/demo-accounts`, `POST /auth/activate`, `POST /auth/sign-in`, `POST /auth/sign-in/authenticator`, `POST /auth/sign-in/recovery-code`, `POST /auth/passkey/request-options`, `POST /auth/sign-in/passkey`, `POST /auth/sign-out`; `POST /auth/mfa/authenticator`, `POST /auth/mfa/authenticator/enable`, `POST /auth/mfa/recovery-codes`; `POST /auth/passkeys/creation-options`, `POST`, `GET /auth/passkeys`, `DELETE /auth/passkeys/{id}` | Anyone; sign-out and the factor endpoints need a signed-in session |
| Companies | `GET` and `POST /api/v1/platform/tenants`, `POST .../tenants/{id}/admins`, `POST .../tenants/{id}/suspend`, `POST .../tenants/{id}/resume` | Platform operator |
| Company settings | `GET`, `PATCH /api/v1/company/settings` | Company admin |
| Employees | `GET`, `POST /api/v1/employees`; `POST /api/v1/employees/import`; `GET`, `PUT /api/v1/employees/{id}`; `POST .../{id}/deactivate`, `POST .../{id}/reactivate`; `POST .../{id}/activation-code`, `POST .../{id}/second-factor/reset`; `GET .../{id}/data-export` | Company admin |
| Teams | `GET`, `POST /api/v1/teams`; `PATCH /api/v1/teams/{id}`; `PUT /api/v1/teams/{id}/managers` | Company admin |
| Clocking | `POST /api/v1/me/clock-in`, `POST /api/v1/me/clock-out`, `GET /api/v1/me/status`, `GET /api/v1/me/timesheet` | Any activated employee |
| Manager views | `GET /api/v1/attendance/presence`, `GET /api/v1/attendance/shifts`, `GET /api/v1/attendance/people` | Manager (own teams and self), company admin |
| Corrections | `POST /api/v1/attendance/shifts`, `PATCH /api/v1/attendance/shifts/{id}`, `POST /api/v1/attendance/shifts/{id}/void` | Manager (own teams and self), company admin |
| Shift history | `GET /api/v1/attendance/shifts/{id}/history` | The employee for their own shifts, a manager of their team, a company admin |
| Audit log | `GET /api/v1/audit-events` | Company admin |
| Payroll (samples) | `GET /api/v1/months?year=2026`; `POST /api/v1/months/{yyyy-MM}/lock`, `POST .../{yyyy-MM}/reopen`; `GET .../{yyyy-MM}/export?format=csv` or `xlsx` | Company admin |

The rules worth knowing before the first call:

- **Clocking:** each clock-in or clock-out sends a new UUID in the `Idempotency-Key` header, and a retry sends the same one. `GET /api/v1/me/timesheet?from=2026-12-01&to=2026-12-31` reads the results back. Every time comes from time.now, or from time.foo when time.now fails.
- **Employees:** `POST /api/v1/employees` answers with a one-time activation code to hand over. Personnel numbers use only A-Z, a-z, 0-9 and `- _ . /`, with at least one letter or digit.
- **CSV import:** `text/csv`, at most 500 rows and 1 MB. The columns are personnel number, display name, sign-in name before the `@`, and an optional team name, separated by `,` or `;`, under the required header row `personnelNumber,displayName,localName,team`. The whole file is checked first: any problem, such as an unknown team, rejects it with every problem listed. Importing the same file again changes nothing. The gateway allows this route 3 minutes instead of 30 seconds.
- **Resets:** `activation-code` resets a forgotten password: every session ends, the old password and the person's passkeys stop working, and the answer carries a new code. `second-factor/reset` removes a lost authenticator and the person's passkeys, so they can enrol again. Both need the admin's two-step sign-in within the last 10 minutes.
- **Edits:** `PUT /api/v1/employees/{id}`, `PATCH /api/v1/teams/{id}`, `PUT /api/v1/teams/{id}/managers` and `PATCH /api/v1/company/settings` send the `ETag` from your last read in `If-Match`: 428 without it, 412 when it is stale.
- **Teams:** an employee joins a team through `teamId`, and new managers must enrol a second factor.
- **Corrections:** a manual shift has `employeeId`, a local `start` and `end` such as `2026-11-30T08:00`, and a `reason`. A time in the repeated autumn hour needs its offset (`2026-10-25T02:30+02:00`), and one in the skipped spring hour is refused. `PATCH` and `void` send the shift's `version` in `If-Match`; every correction needs a reason and an `Idempotency-Key`.
- **Payroll:** the month endpoints answer with samples (owner decision 2026-12-02). Every month reads `Open`, a lock answers `Locked` but keeps nothing, a reopen needs a reason on one line, and the export is a fixed table of two made-up people in CSV or XLSX. Nothing is stored or audited, and corrections are never blocked.
- **Data export:** `GET /api/v1/employees/{id}/data-export` downloads one person's data as a JSON file, for an employee who asks for it (FR-20). It holds the employee, the account's settings without any password, key or code, every shift as the shift history shows it, and the audit events about them. What they did to colleagues keeps only the time and the action. Each download is audited.
- **Lists:** the shift list and the audit log both need `from` and `to`: a range of at most 31 days, both ends included. Shifts filter by `employeeId`, `teamId` and `flag` (such as `missing-clock-out`); the audit log, newest first, by `actor` and `action`. Both come page by page: send an answer's `next` back as `after` for the following page.
