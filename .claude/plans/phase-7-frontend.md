# Phase 7: the React front end, for all four roles

## Context

Phases 0 to 6 are merged: everything works through the API, but only with technical tools. Phase 7 adds the browser app the specification describes:
- React 19, Vite 8 and TypeScript 7 in `web/attendance-web/`, served by the API from the same origin;
- TanStack Query, React Router, react-i18next, MUI with MUI X Date Pickers, React Hook Form and Zod;
- a client generated from `docs/openapi/v1.json`, with CI failing on drift;
- German (Switzerland) and English, with every time shown in the company's zone (FR-21);
- an installable app manifest;
- Vitest and Playwright.

**Gate G2:** every functional requirement, FR-01 to FR-22, passes in the browser. **Met** in #37: [`docs/g2-report.md`](../../docs/g2-report.md).

**Your decisions (2026-12-02):**
- MUI's standard look in **deep blue #1F4E79**, with no mocks. Each UI pull request comes with German and English screenshots for you to approve.
- The app is named **"Attendance"** and gets a small clock icon in that blue.
- Screens for **all four roles**, the operator included. That needs a company list endpoint.

Two read-only explorations and two independent design passes checked this plan against the code.

## Technical decisions (to be recorded in DECISIONS.md)

**Tooling for TypeScript 7.** TypeScript 7 has no JavaScript compiler API, so typescript-eslint and openapi-typescript cannot run beside it.
- **Linting:** oxlint 1.94 (typescript, react with the hooks rules, jsx-a11y, import and vitest plugins; type-aware through oxlint-tsgolint). Vite's own TypeScript 7 template makes the same choice.
- **Type generation:** openapi-typescript 7.13 runs in a small `contract/` npm workspace with its own TypeScript 5.9.3, and writes the committed `src/api/schema.d.ts`.
- **No comments:** a local oxlint plugin reports any comment in `src/`. If that plugin feature misbehaves (it is still alpha), a script over oxc-parser takes its place.
- **Formatting:** Prettier 3.10.1.

**Node and versions.**
- Node 24.22.3, pinned in `.nvmrc`; the browser simulation the unit tests use needs at least 24.15.
- Exact versions: the newest release at least 14 days old, recomputed on the day each package is added. `package-lock.json` and `npm ci`.
- `.npmrc`: `engine-strict`, `save-exact` and `ignore-scripts`.
- Dependabot for npm: weekly, grouped, with a 14-day cooldown.

**Serving the app.**
- Vite builds into `src/Attendance.Api/wwwroot`, which is gitignored. There is no MSBuild hook, so .NET builds never need Node. CI, and later the Phase 9 image, build the app first.
- `UseStaticFiles` runs before authentication, so assets never trigger a session lookup. `/assets/*` are cached as immutable.
- `WebAppShell` answers client routes through an anonymous GET and HEAD endpoint, last in order. Its `ClientRoute` constraint refuses `api`, `auth`, `openapi`, `scalar`, `health` and `alive`, so unknown API paths still answer 401 or 404 as today. A test pins that every mapped route uses one of those prefixes.

**Content Security Policy: self-only, with a fresh nonce for each page.**
- `WebAppShell` puts a new nonce into `index.html`, which the Emotion cache and Vite's `html.cspNonce` pick up.
- The header: `Content-Security-Policy: default-src 'self'; style-src 'self' 'nonce-…'; object-src 'none'; base-uri 'none'; form-action 'self'; frame-ancestors 'none'`.
- Only the app's page gets it, so Scalar keeps working in Development.
- The gateway adds `X-Content-Type-Options: nosniff` to every answer, and HSTS outside Development.
- No `<style>` elements in components and no `dangerouslySetInnerHTML`.

**Development.**
- `aspire run` adds `AddViteApp("web")` on port 5173 (Aspire.Hosting.JavaScript 17.0.0). It forwards `/api` and `/auth` to the gateway, so development is one origin too: cookies, antiforgery, and passkeys on localhost.
- The setting `Web:DevServer=false` turns it off; the end-to-end fixture uses it.

**The contract the generated client needs.**
- Every `/auth` answer gets declared: `next` on the sign-in steps; 204 for activate and passkey add and remove; the authenticator setup and the recovery codes.
- `ProblemDocument` adds `code` to the problem schemas, and the optional `offsets` and `unknownTeams`.
- `EntityTags.Document` declares `If-Match` on the six versioned writes, and the `ETag` answers.
- `Retry-After` is declared on 429 and 503.
- `OpenApiTests` moves into `Attendance.Api.Tests` through `WebApplicationFactory` (Mvc.Testing 11.0.0). The contract can then be regenerated locally without Docker.

**The client's API layer.**
- openapi-fetch, with one antiforgery middleware:
  - one shared token fetch;
  - the token on writes;
  - the token dropped after a 401, a completed sign-in step or sign-out, together with the query cache;
  - one retry after `antiforgery-invalid`.
- One problem helper translates `code` (and the `errors` keys) into messages.

**Browser tests.**
- Playwright for .NET 1.65.1, inside `Attendance.EndToEnd.Tests`, in a serial `SerialBrowser` collection with a `BrowserFixture`. They reuse the one AppHost start, `FakeTimeSources` (needed for FR-09 and FR-12), the seed helpers and `Totp`.
- Every page records CSP violations, and the list must stay empty.
- Passkeys run through Chromium's virtual authenticator.
- Accessibility runs through axe (Deque.AxeCore.Playwright, MPL-2.0; test-only).
- Screenshots: phone (390×844) and desktop (1280×800), in German and English. CI uploads them, and I send them to you before each UI pull request merges.

**CI stays one job.**
- Node is set up with a cache. The order: `npm ci`, format, lint, type check, Vitest, the contract drift check, and the build into the API.
- Then the .NET build and tests, and the Chromium install.
- Screenshots are uploaded even when a step fails.
- Expected time: 16 to 18 of the job's 30 minutes by the end of Phase 7.

**Smaller choices.**
- No service worker: offline clocking is excluded, and a cache could show a stale status. The manifest alone makes the app installable.
- Browsers in other languages get German.
- Activation codes, including those from an import, are shown once with copy and print, and never offered as a file.

## Backend additions

| # | Addition | PR |
| --- | --- | --- |
| 1 | `SessionView` gains `companyName`, `timeZone`, `signedInAt`, `authenticatorEnabled` and `recoveryCodesLeft`, for the header, times and the account page | 7a |
| 2 | Hosting, headers, the contract declarations and `OpenApiTests` in Api.Tests (above). The gateway exempts `/assets/` from its per-address limit, so an office behind one address cannot be refused just loading the app | 7a |
| 3 | `GET /api/v1/platform/tenants` (Operator) lists the companies: id, code, name, status and zone. Operators have no company, so it goes through a new `EXECUTE AS OWNER` procedure, `security.CompanyDirectory` (a migration plus a `SecurityMigrations` helper), granted to `attendance_app` only, the same pattern as `CompaniesForJobs`. `DatabaseSecurityTests` pins it, and a test shows the API login still sees only its own `Tenants` row directly | 7b |
| 4 | `GET /api/v1/attendance/people` (Manager) lists the teams and people the caller reaches, with the same rule as `EfShiftViews`: everything for an admin; for a manager, the teams they manage, their members and themselves. It feeds the team filters and the "add shift for" picker | 7c |
| 5 | The audit log shows names (`actorName` through `AccountNames.OfAsync`), not `user:<id>` | 7d |

## Screens and flows

**Routes and guards.**
- **Public:** `/sign-in` (every step on one page), `/activate`, `/about` (with the time.now attribution).
- **After sign-in:**
  - `/enrol` for an enrolment-only session;
  - `/account` for everyone;
  - employees: `/clock`, `/timesheet?view&date` and `/shifts/:id`;
  - managers: `/team/presence` and `/team/shifts`;
  - company admins: `/admin/employees[/:id]`, `/admin/import`, `/admin/teams`, `/admin/settings`, `/admin/audit` and `/admin/payroll`;
  - the operator: `/platform/companies`.
- **Landing pages:** employees and managers go to the clock, an admin without the employee role to employees, the operator to companies.
- **Navigation:** an app bar with the company name; a side drawer from tablet width; a bottom bar on phones.
- **One guard reads the session:** signed out goes to sign-in, returning afterwards; an unfinished second factor goes to enrolment; a missing role goes to the landing page.

**Sign-in (7a, 7b).**
- The password step's answer leads to the next step:
  - `signed-in`: reload the session and the antiforgery token;
  - `enrol-mfa`: go to `/enrol`;
  - `authenticator`: a code or a recovery code, with "start again" after the step's 5 minutes;
  - `passkey`: through the browser's native WebAuthn JSON calls.
- One message covers wrong credentials and lockout, so a lockout is not revealed. An inactive account, a suspended company and 429 get their own messages.
- **Activation:** sign-in name, code and the password twice. Password rule codes become messages.
- **Enrolment:**
  - a QR code drawn locally as SVG from `authenticatorUri`, and the key in groups of four;
  - after enabling, the 10 recovery codes shown once, until "I stored them";
  - or a passkey instead.
- **The account page:** authenticator state, recovery codes left with renewal, passkeys (add and remove, with the last-factor and limit answers), and sign-out with a full reload.
- **Re-authentication:** a `reauthentication-required` answer opens a dialog with the sign-in name fixed, then retries the request once.

**Employee (7c).**
- **Clock screen, phone first:**
  - a status card with the recorded time and its source;
  - a running timer from the browser clock, for display only;
  - one 56 px button, and a live region announcing the result;
  - flagged shifts, linking to their history.
- **The `Idempotency-Key`** lives in a store that survives navigation, one per tap.
  - Answers that drop the key: success, the stored 409s (already in, not in, past the limit), 403 and 422.
  - Answers that keep the key: network errors, 504, 503 (a "time service unavailable, nothing recorded" message and Try again after `Retry-After`), 429, and the transient 409s (one automatic retry).
- **Timesheet:** day, week (Monday to Sunday) and month views, with totals as h:mm and chips for open, missing clock-out, manual, corrected and voided (voided not counted).
- **Shift history:** the punches with their provider, and each correction with before, after, reason and the corrector's name.

**Manager (7c).**
- **Presence:** refreshes every 60 s, with a team filter.
- **Team shifts:** at most 31 days, filters in the URL, "Load more" for paging, cards on phones.
- **Add, correct and void:** every one needs a reason. Corrections send the row's version in `If-Match`.
- **Keys:** the same body keeps its `Idempotency-Key`; any change gets a new one.
- **DST:** `offset-required` lists the zone's offsets (for example "02:30 MESZ, UTC+02:00") for the manager to pick, then resends. The other time errors sit on their field; 412 reloads the shift and keeps the manager's inputs.

**Admin (7d).**
- **Employees:**
  - a paged list, with "pending activation" shown, and a warning when the account and employee states disagree;
  - add, with the code shown once (it is never kept in the query cache);
  - edit, retried once after a 412 when only sign-ins changed the version.
- **Resets:** a hint to reset the password before the second factor when both may be compromised; a confirmation, and the re-authentication prompt.
- **Data export:** a download, with a note that it is audited.
- **CSV import:** a template, a per-row result, and the rejection report built from the `line N: field` keys plus the unknown teams.
- **Teams and managers.**
- **Settings:** retention notes that nothing is deleted.
- **Audit log:** names shown, and `Shift/…` entries link to the shift history.
- **Payroll:** a permanent "sample data" banner.

**Operator (7b).** The companies table; create a company (the zone from `Intl.supportedValuesOf`, Europe/Zurich by default); invite its admin (the code shown once); suspend and resume, each with a confirmation.

**Languages and formatting.**
- Namespaces `common`, `auth`, `clock`, `team`, `admin`, `platform` and `problems`, in `de-CH` and `en`, with types taken from the English files. A test checks both languages have the same keys.
- Every problem `code`, `errors` key, password rule and import problem has its own message.
- Times use `Intl.DateTimeFormat` in the company zone; calendar dates are formatted in UTC so they never shift.
- Date pickers use the dayjs adapter as plain wall time, sent as `yyyy-MM-ddTHH:mm`.
- German texts are longer, so layouts take no fixed widths, and German screenshots come first.

**Accessibility.**
- WCAG 2.2 AA at 360 px first.
- Labels and errors are linked, focus moves to the first error, buttons are at least 48 px, an icon goes beside every status colour, reduced motion is respected, and paste works in code fields.
- jsx-a11y in lint and axe in the browser tests.

## Pull requests

Each pull request comes with an independent review, extended with front-end checks:
- no time is ever sent;
- the key lifecycle;
- no secret is kept in memory or the cache;
- CSP;
- accessibility;
- both languages have the same keys.

Each UI pull request also has its screenshots approved by you.

| PR | Contents | Browser tests |
| --- | --- | --- |
| 7a Foundation | The scaffold and tooling, hosting and headers, the contract, the client, `SessionView`, the shell (app bar, navigation, language switch, theme in #1F4E79), password sign-in and sign-out, About, the manifest and icon, CI, the browser fixture; docs and the plan file | The page loads with no CSP violation; a deep link works; unknown `/api` paths still answer 401 or 404; the language switch; sign-in and sign-out as the demo employee; screenshots |
| 7b Sign-in and operator | The second steps, activation, enrolment, the account page, re-authentication; operator screens and the company list (addition 3) | FR-01 end to end: the operator creates a company, the admin activates and enrols; recovery code; passkey; re-authentication when removing a passkey; suspend and resume |
| 7c Employee and manager | Clock, timesheet, history, presence, team shifts, add, correct and void; addition 4 | FR-05 to FR-15 and FR-21 |
| 7d Administration | Employees (import, resets, export), teams, settings, audit log, payroll; addition 5; the axe sweep and the screenshot tour; the G2 report; docs, the spec and the summary page | FR-02 to FR-04, FR-16 to FR-18, FR-20, FR-22 |

## G2 checklist (every FR in the browser)

| FR | Browser test (PR) |
| --- | --- |
| 01 | The operator creates a company and the admin code shows once; the admin activates and enrols (7b) |
| 02 | Adding an employee shows the code once; a bad import shows its report, and a good one imports (7d) |
| 03 | Deactivation ends the session and refuses sign-in, and the records stay (7d) |
| 04 | A manager of two teams filters by both (7d) |
| 05, 06 | Clock-in shows the scripted provider time; clock-out shows the duration (7c) |
| 07 | Clock requests carry no body (7c) |
| 08 | A double tap, and a lost answer retried, give one shift (7c) |
| 09 | With both providers down: the message, nothing recorded, the same key then succeeds, the refusal audited (7c) |
| 10, 11 | Status, and day, week and month totals equal the sum of the shifts (7c) |
| 12 | A clock-out past the limit is refused and the shift is flagged for the employee and the manager (7c) |
| 13 | Add, correct and void with reasons; the employee sees the originals; a stale edit is explained (7c) |
| 14 | 2026-10-25 02:30 asks for CEST or CET; 2026-03-29 02:30 is refused (7c) |
| 15 | Presence and the flag filters (7c) |
| 16, 17 | Lock and reopen samples; CSV and XLSX downloads (7d) |
| 18 | The audit log shows the clock-in, the correction, the data export and the sign-in, with names (7d) |
| 19 | Dropped (2026-12-02); the settings page states retention (7d) |
| 20 | The data export downloads (7d) |
| 21 | Both languages; a browser set to New York still shows Zurich times (7c) |
| 22 | A password reset gives a new code, the employee activates, the old password fails (7d) |

## Key files

- **New:**
  - `web/attendance-web/`:
    - config: `package.json`, `package-lock.json`, `.nvmrc`, `.npmrc`, `.oxlintrc.json`, `lint/no-comments.js`, Prettier files, the tsconfig files, `vite.config.ts`;
    - `contract/` and `index.html`;
    - `public/manifest.webmanifest` and `public/icons/`;
    - `src/{main.tsx, theme.ts, router.tsx, api/, i18n/, format/, layout/, auth/, clock/, team/, admin/, platform/}`.
  - `src/Attendance.Api/WebApp/{WebAppFiles, WebAppShell, ClientRoute}.cs`.
  - `src/Attendance.Api/OpenApi/ProblemDocument.cs`, plus `EntityTags.Document`.
  - `tests/Attendance.EndToEnd.Tests/Browser/` and `tests/Attendance.Api.Tests/OpenApiTests.cs`.
  - The company directory procedure migration (7b) and the people read (7c).
- **Changed:**
  - `src/Attendance.Api/Program.cs`, `Auth/AuthEndpoints.cs` and `Auth/SessionView`;
  - `src/Attendance.Gateway/GatewayRegistration.cs`;
  - `src/Attendance.AppHost/Program.cs` and `.csproj`;
  - `Directory.Packages.props`, `docs/openapi/v1.json`, `.github/workflows/ci.yml`, `.github/dependabot.yml`, `.gitignore`, `.editorconfig`;
  - the docs: README, CLAUDE.md, DECISIONS.md, the threat model, `docs/claude-code.md` (including the #25 row), `.claude/plans/phase-7-frontend.md`, the spec's technology table and decision log.

## Verification

For each pull request:
- **Local checks:** `npm run format:check`, `lint`, `typecheck`, `test` and `build`; `dotnet build -c Release` with 0 warnings; the unit suites; `ATTENDANCE_WRITE_OPENAPI=1 dotnet test tests/Attendance.Api.Tests` regenerates the contract without Docker; gitleaks.
- **CI:** runs everything, including the browser tests and the end-to-end suite, and uploads the screenshots.
- **Approval:** I send you the German and English screenshots (phone and desktop) and wait for your OK.
- **Review and merge:** the independent review goes round by round until nothing above minor remains, then a squash-merge after green CI.

After 7d comes the G2 report: every FR mapped to a passing browser test. Done in #37 ([`docs/g2-report.md`](../../docs/g2-report.md)); 7d-2 and 7d-3 went out together as that one last pull request (owner decision 2026-12-03), and the project closed as a complete, tested demo. The local `aspire run` walkthrough, which also covers the UI, stays open until the machine has memory free.

## Risks and limitations

- **TypeScript 7 tooling:** whether npm places the contract workspace's TypeScript 5.9 correctly, and whether tsgolint handles project references. The fallback is a separate lock file in `contract/`.
- **CSP:** a library that inserts its own `<style>` would break the strict CSP; the violation recorder catches it.
- **Build before start:** the app must be built before the API starts, which CI ensures.
- **Gateway limits:** API calls still count against the per-address limits. Whether the customer's staff share one public address at work belongs to the Phase 8 load test.
- **Re-authentication test:** a browser test cannot wait out the 10-minute fresh sign-in window, so admin resets cover re-authentication through the passkey-removal path.
- **Run locally:** `nvm install 24.22.3` once.
