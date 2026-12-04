# Attendance: one-tap demo sign-in buttons on the sign-in page

## Context

The owner asked on 2026-12-04: "front - login page - add button login for each role (instead typing it, for demo)".

**What exists today:**
- `aspire run` and every deployment have four demo accounts while the AppHost parameter `demo-accounts` is `true` (its default). The four are `demo@platform`, `admin@demo`, `manager@demo` and `employee@demo`.
- Since PR 41 they sign in with the password alone. Today a visitor copies the name and password from the README into the form.
- The values live in `DemoCredentials` (`src/Attendance.Infrastructure/Demo/DemoCredentials.cs`), the README and `.gitleaks.toml`, and `DemoAccountTests` checks that the three agree.
- Only the migrations service reads the switch today (`Demo__Enabled`, bound to an internal `DemoOptions` in `src/Attendance.MigrationService/DemoOptions.cs`). The API does not know whether the demo is on.

**Outcome:** four buttons on the sign-in page, one per role. A tap signs in as that demo account. The buttons appear only while the demo is on, so a real customer's deployment (`demo-accounts=false`) never shows them.

**Architectural concerns, named before any code:**
- **The browser can't know whether the demo is on.** Hard-coding the four accounts in the web app would copy `DemoCredentials` and show the buttons on a real customer's deployment too. So the API lists them from `DemoCredentials`, and only while `Demo:Enabled` is true. The AppHost passes the same `demo-accounts` parameter to the API as to migrations.
- **One sign-in path.** A tap fills the existing form and submits it through the same `POST /auth/sign-in`. It does not use a new server-side "sign in as role" endpoint. So rate limits, lockout, the second step a visitor may add, the "account inactive" answer and sessions all behave exactly as for typed sign-ins.
- **The passwords reach the browser.** They are already public in the README, and the README already says anyone who reads it can sign in to a deployment while the demo is on. With this change, anyone who opens the sign-in page can sign in too. The exposure is the same; it only takes one tap. The answer carries `Cache-Control: no-store`. The README, threat model and CLAUDE.md wording change to "anyone who opens the sign-in page or reads this README".
- **Reuse.** The button labels reuse the existing role names in `common.json` (`roles.Employee` "Employee" / "Mitarbeitende", `roles.Manager` "Team lead" / "Teamleitung", `roles.CompanyAdmin` "Administration", `roles.Operator` "Platform operation" / "Plattformbetrieb"). The new texts are only the section heading, one intro line and the button's accessible name.

## Work

The work happens in the worktree `C:\Dev\attendance-wt`, on branch `demo-sign-in-buttons` from origin/main 78cf388. `C:\Dev\attendance` stays untouched for the owner's `aspire run`.

**Server**
- `DemoUser` (`src/Attendance.Infrastructure/Demo/DemoUser.cs`) gains `AccountRole Role`, set in `DemoCredentials` (Operator, CompanyAdmin, Manager, Employee). `DemoAccounts.EnsureAccountAsync` takes the role from the person instead of a separate argument. `DemoCredentials.All` keeps the button order.
- `DemoOptions` moves to `src/Attendance.Infrastructure/Demo/DemoOptions.cs` and becomes public, so the switch has one home. It still defaults to off. The migrations service keeps binding it; the API binds it too.
- `GET /auth/demo-accounts` goes in `src/Attendance.Api/Auth/AuthEndpoints.cs`:
  - anonymous, like `/auth/session`; a GET, so the antiforgery filter does not apply;
  - answers `DemoAccountView[]` (`role`, `signInName`, `password`): the four from `DemoCredentials` while the demo is on, `[]` while it is off;
  - always sends `Cache-Control: no-store`;
  - `AuthDocument` marks `role` as an enum of the four role names, the way it already does for `SignInView.next`, so the generated TypeScript type matches `Role` in `auth/session.ts`.
- `src/Attendance.AppHost/Program.cs`: the API gets `.WithEnvironment("Demo__Enabled", demoAccounts)`.
- Then regenerate `docs/openapi/v1.json` (`ATTENDANCE_WRITE_OPENAPI=1 dotnet test tests/Attendance.Api.Tests`) and the web client's `schema.d.ts` (`npm run contract`).

**Web app** (`web/attendance-web/src/auth/`)
- `demoAccounts.ts`: a react-query hook in the style of `sessionQuery`. A failed read means no buttons; there is no error message, because typing still works.
- `SignInPage.tsx` passes the list to `SignInSteps`, which passes it to `PasswordStep`. The re-authentication dialog passes none, so it never shows the buttons.
- In `PasswordStep`, below the Sign in button (and the passkey button):
  - a divider and a small heading, "Demo accounts" / "Demo-Konten";
  - one line, "Sign in with one tap. These accounts are shared by everyone." / "Mit einem Tipp anmelden. Alle teilen sich diese Konten.";
  - four outlined buttons in two columns, or one column where the German names don't fit.
- **What a tap does:**
  - it puts the name and password into the two fields (`setValue`) and submits the same form, so the visitor sees the name it used;
  - while signing in, every button is disabled.
  - A second step a visitor added leads to the code step, and the demo section goes away with the password step.
  - A refusal, such as an account switched off or too many tries, shows the usual message.
- **Accessible name:** "Sign in as Team lead" / "Anmelden als Teamleitung". It contains the visible text, as WCAG 2.5.3 asks, and the buttons sit in a group labelled by the heading.
- New texts go in `i18n/en/auth.json` and `i18n/de-CH/auth.json` (`demo.title`, `demo.intro`, `demo.signInAs`).

**Tests**
- `tests/Attendance.Api.Tests`: demo on gives the four, in order, equal to `DemoCredentials`, with `no-store`; demo off or unset gives `[]`. `OpenApiTests` passes with the regenerated contract.
- `tests/Attendance.EndToEnd.Tests/AppHostModelTests.cs`: the API and migrations get the same `demo-accounts` parameter.
- Vitest, `SignInPage.test.tsx`:
  - the four buttons show their role names in both languages;
  - a tap on Team lead sends `manager@demo` with its password to `/auth/sign-in`, shows the name in the field and lands on the return path;
  - an `authenticator` answer moves to the code step;
  - a refusal is shown;
  - the buttons are disabled while signing in;
  - an empty list, or a failed read, shows no section;
  - the re-authentication dialog has no buttons.
- Browser, `tests/Attendance.EndToEnd.Tests/Browser/SignInPageTests.cs`, CI only:
  - one tap on "Mitarbeitende" signs in as the demo employee and lands on the clock with Demo AG in the bar;
  - the four `sign-in` screenshots (German and English, phone and desktop) now show the section;
  - axe checks them.
  - The browser collection runs after `DemoAccountTests`, which leaves the four restored, so the demo employee is active.
- The test values reuse the passwords `.gitleaks.toml` already allows, so there is no new literal.

**Docs**
- **README:**
  - "Demo accounts": signing in by a tap on the sign-in page, or with the password; the public-credentials bullet says "opens the sign-in page or reads this README";
  - the endpoint table gets `GET /auth/demo-accounts`;
  - the `Program.cs` copy in the fold is refreshed (`ReadmeTests`);
  - the Vitest and browser test lists mention the buttons.
- **CLAUDE.md, "Demo accounts":** the API lists the four only while `Demo:Enabled` is true, a tap uses the normal sign-in, and the values have one home.
- **DECISIONS.md:** a 2026-12-04 row for the owner's ask, plus my design calls (listed by the API only while the demo is on; a tap fills and submits the normal form).
- **`docs/threat-model.md`:** the demo Spoofing row says the sign-in page shows the four while the demo is on.
- **`.claude/plans/demo-sign-in-buttons.md`:** this plan, plus a row in `.claude/plans/README.md`.
- **`docs/claude-code.md`:** a row for this pull request.
- **Outside the repo, after the merge:** the spec doc's section 7 bullet and decision row, the summary page, and memory.

## Verification

- **Locally:**
  - `dotnet build -c Release` (warnings are errors);
  - `Attendance.Api.Tests`, `Attendance.Infrastructure.Tests` and `Attendance.Architecture.Tests`;
  - in `web/attendance-web` with Node 24.22.3 by path: `npm run typecheck`, `lint`, `format:check`, `test` and `contract:check`;
  - a CR count of 0 in changed files, and gitleaks on the branch.
- **Not locally:** no second AppHost and no end-to-end run; CI runs those.
- **Screenshots:** CI's `sign-in` screenshots in German and English, phone and desktop, go on a private review page for the owner's approval before the merge. No dashboard token or secret appears in them; the demo passwords are masked in the field.
- **Review and merge:**
  - an independent review agent in rounds until nothing above minor is left;
  - CI green;
  - squash-merge with `--match-head-commit`, delete the branch and remove the worktree.
- **Not live yet:** nothing is deployed. The owner's local `aspire run` gets the buttons after a pull and restart.
