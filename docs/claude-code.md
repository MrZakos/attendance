# How Claude Code was used

Claude Code wrote this system, from the specification to the code, tests, migrations, CI and documentation. The owner made every product decision, approved every plan and held the secrets. This page shows how that worked, with evidence you can check, and where Claude Code's output needed review, correction or a person.

## The deliverables

| Item | Where |
| --- | --- |
| Rules Claude Code follows in this repository | [`CLAUDE.md`](../CLAUDE.md) |
| The `.claude` directory | [`.claude/`](../.claude/): the approved work plans, the independent reviewer's brief, and a snapshot of the project memory |
| Work plans, one per phase, each approved by the owner before any code | [`.claude/plans/`](../.claude/plans/) |
| Decisions, alternatives, edge cases, exclusions and limitations | [`DECISIONS.md`](../DECISIONS.md) |
| Specification (living document, written with Claude) | [Specification and Implementation Plan](https://claude.ai/artifact/2Bn8VRswC8dcU11gqaxbWB) |
| Every change | Pull requests [#1](https://github.com/MrZakos/attendance/pull/1) to the latest, each with a description of what changed and what was checked, and from #3 on what the independent review found |

Commits made by Claude Code carry `Co-Authored-By: Claude Opus 5.5` and a `Claude-Session` link.

## The workflow

```mermaid
flowchart LR
    spec["Specification<br/>(D1-D12 asked as prompts)"] --> plan["Plan mode:<br/>phase plan"]
    plan -->|owner approves| code["Code, tests,<br/>migrations, docs"]
    code --> local["Local build (0 warnings)<br/>and unit tests"]
    local --> pr["Pull request"]
    pr --> review["Independent review agent<br/>(fresh context, read-only)"]
    pr --> ci["CI: build, all tests<br/>incl. end to end, gitleaks"]
    review -->|findings| code
    ci -->|failures| code
    review -->|clean| merge["Squash merge"]
    ci -->|green| merge
    merge --> memory["CLAUDE.md and<br/>memory updated"]
```

1. **Specification first.** Claude Code drafted the specification as a Claude Doc. It researched the time providers (live probes on 2026-11-30), checked package versions, and put the twelve decisions D1-D12 to the owner as prompts, each with a recommended default and alternatives. The owner changed two of them: D1, dropping Azure Maps for time.foo, and D7, no break tracking.
2. **Plan mode for every phase.** Before writing code, Claude Code wrote a plan and the owner approved it. The plan named the files, the tests and the risks. Six plans cover Phases 0-5.
3. **Decisions as prompts.** Open product questions went to the owner as multiple-choice prompts with a recommended option, for example the Phase 5 questions and the choice of CI-only verification.
4. **Implementation.** Claude Code wrote the code, tests, EF Core migrations (generated, then extended with row-level security helpers), OpenAPI contract, CI workflow, threat model and docs.
5. **Local verification.** `dotnet build -c Release` with warnings and analyzers as errors, then the unit suites, before every push. Until partway through Phase 5b the end-to-end suite also ran locally.
6. **An independent review per pull request, from Phase 2 (PR #3) on.** A separate agent with a fresh context reviewed each change, read-only. It was briefed with the scope and the rules but not with Claude Code's own conclusions. From PR #10 on, fixes went back to the same reviewer until it reported nothing above minor; before that, fixes were checked by their tests and CI. A few findings were deferred on purpose or left as designed, for example the data protection key ring (Phase 9); the pull request says so each time.
7. **CI and merge.** A pull request was merged (squash) only with CI green and, from #3 on, nothing above minor left open from the review, except findings deferred on purpose and stated in the pull request.
8. **Memory.** `CLAUDE.md` was updated in each pull request, the project memory note as the work went on (the snapshot in `.claude/memory/` is from 2026-12-02), and the specification's decision log after each phase. That let the work continue across automatic context compactions.

## Evidence by pull request

| PR | Phase | What the independent review or CI found |
| --- | --- | --- |
| [#1](https://github.com/MrZakos/attendance/pull/1) | 0 Foundation | No review recorded. Findings (Asp.Versioning and OpenAPI incompatibility, Redis without TLS, SqlClient and invariant globalization) are in the spec's decision log |
| [#2](https://github.com/MrZakos/attendance/pull/2) | 1 Domain and trusted time | No review recorded; 78 tests and 2 live provider contract tests green |
| [#3](https://github.com/MrZakos/attendance/pull/3) | 2 Persistence and isolation | **7 issues**, for example an idempotency takeover that could reset a completed key, an unfiltered companies table, a context created before the company was set, a claim racing a release |
| [#4](https://github.com/MrZakos/attendance/pull/4) | 3a Accounts and MFA | **2 high, 5 medium**: a correct password reset the failure count before the second step (codes guessable past lockout); session fixation; recovery codes broken after one use and unsalted |
| [#5](https://github.com/MrZakos/attendance/pull/5) | 3b Passkeys | **4 medium, 3 low**: replayable captured sign-in, a thief's sessions surviving a passkey removal, no size limits, origin checked only against a header |
| [#6](https://github.com/MrZakos/attendance/pull/6) | 4a Employees | **1 medium, 4 low**: a second add revoking the code the first had just returned; a suspended company's admin could still add employees |
| [#7](https://github.com/MrZakos/attendance/pull/7) | 4b Clocking API | **1 should-fix**: clock-out read the latest shift instead of the open one; 3 minor |
| [#8](https://github.com/MrZakos/attendance/pull/8) | 5a Gateway | **1 blocker** (paths under `/health/` skipped the rate limits) and 3 should-fix: Aspire's publish-mode forwarded-headers switch, one address holding every slot, chunked bodies |
| [#9](https://github.com/MrZakos/attendance/pull/9) | 5b Metrics | **2 should-fix**: a histogram sum read as a counter; some clock answers uncounted |
| [#10](https://github.com/MrZakos/attendance/pull/10) | 5c-1 Teams and managers | **3 should-fix over four rounds**, all in the cross-database role update: a stale Manager role after a partial failure, a dirty change tracker on retry, a false 412 after a retried commit |
| [#11](https://github.com/MrZakos/attendance/pull/11) | CI flake fix | **Blocker in Claude Code's first fix:** the reviewer's probe showed the `Source` check could never match the real exception. It also traced the real cause, a connection left open without the company set |
| [#12](https://github.com/MrZakos/attendance/pull/12) | 5c-2 Employees | **4 should-fix**: an edit not safe to retry across the two databases, a half-done deactivation invisible to the admin, a timing-dependent test, an optional `teamId` that silently removed the team |
| [#14](https://github.com/MrZakos/attendance/pull/14) | 5c-3 Resets | **3 should-fix over four rounds**: resetting the authenticator before the password let an intruder keep a passkey; a reset made an activated employee look new; a test that could fail at random. CI then caught a false failure in a test's timing. One finding became an owner decision: admins sign in again before a reset |
| [#15](https://github.com/MrZakos/attendance/pull/15) | Demo accounts | **Plan review:** 4 blocking problems before any code (passwords against the rules, a migrator that would not start, a back door through the real operator, gaps in the repair). **PR review:** 1 blocker (switch-off cannot undo what visitors built with the demo operator) and 4 should-fix over four rounds |
| [#16](https://github.com/MrZakos/attendance/pull/16) | 5c-4 CSV import | **4 should-fix over five rounds**: the parser did all its work before the 500-row cap (1 MiB of blank lines allocated about 136 MiB); a header in another language was imported as an employee; a full file could outlast the gateway's 30 s and lose every code; the invisible-character check read UTF-16 units, so characters above U+FFFF passed. Plus 17 minor points |
| [#17](https://github.com/MrZakos/attendance/pull/17) | Personnel numbers | **Review:** no should-fix; its doc points and two optional suggestions (numbers made only of marks, a database check) were taken. **CI:** the first check constraint refused every hyphen, because SQL Server reads `/-]` in a `LIKE` set as a range; a LocalDB probe confirmed the bug and the fix |
| [#18](https://github.com/MrZakos/attendance/pull/18) | 5d-1 Corrections | **4 should-fix over three rounds**: a retry after a lost commit acknowledgement refused its own change; a flagged shift blocked every later fix for that person; a void without `If-Match` could discard a colleague's correction; the test for the replay path could not fail (a mutation check now proves it). Plus 17 minor points |
| [#19](https://github.com/MrZakos/attendance/pull/19) | 5d-2 Manager views | **1 should-fix over two rounds**: several documented rules had no test that could fail (a manager's own shifts, the employee filter, two of the marks, presence leaving out flagged shifts, and its order). Plus 7 minor points, among them ids sorting one way in C# and another in SQL Server |
| [#20](https://github.com/MrZakos/attendance/pull/20) | 5e-1 Audit log | **1 should-fix over two rounds**: no test could catch a broken order among audit events sharing a time, since their ids rose with time. Plus 5 minor points, among them a 500 for days at the calendar's ends and filters called exact while the collation ignores case. CI also caught a timing test that measured the parallel suite instead of the import |
| [#21](https://github.com/MrZakos/attendance/pull/21) | 5e-2 Worker jobs | **Design review, before the code was finished:** 1 blocking problem (the sweep's tolerance argument relied on a skew bound that two agreeing time providers override; fixed by measuring on the database's clock) and 3 should-fix (outcomes decided by exception type, a held lock indistinguishable from Redis being down, one failing company stopping the rest). **PR review:** 2 should-fix over two rounds (a column grant that limited columns but not values, so a leaked worker password could void or restore shifts, now a flag-only owner procedure; untested company isolation) and 9 minor |
| [#22](https://github.com/MrZakos/attendance/pull/22) | Phase 5 docs | **2 should-fix over two rounds** in the README's API section: the audit log's required `from` and `to` were missing, so a first call would get 400, and the shift history said "a manager" where only a manager of the employee's team may read it. Plus 9 minor points. CI also caught a timer race in the gateway, fixed in #23 |
| [#23](https://github.com/MrZakos/attendance/pull/23) | Gateway timer race | **1 should-fix over two rounds**: the new test repeated the code's formula, so a grace of zero still passed (now a per-route rule that fails with equal timers). Plus 3 minor points, among them a claim that the gateway always answers first, while YARP's connect timeout and a refused connection still give its bare 504 and 502. The reviewer's race probe showed 3 bare 504s in 5,200 requests with equal timers, and none in 13,200 with the grace |
| [#24](https://github.com/MrZakos/attendance/pull/24) | 6a Payroll samples | **1 should-fix over two rounds**: the contract showed `format` as optional while the endpoint refuses a request without it, so a client generated from it could make a call that always fails. Plus 6 minor points, among them end-to-end gaps (reopen and export outside the no-audit check) and overstated wording. The reviewer also opened the generated workbook in desktop Excel: no repair prompt |
| [#25](https://github.com/MrZakos/attendance/pull/25) | 6b One person's data export | **1 blocker and 1 should-fix over two rounds**: the gate test read the clock answer's `id` instead of `shiftId` (already fixed when the review arrived), and the end-to-end secret check searched only the escaped JSON body, so a leaked reply or hash could never fail it. Plus 8 minor points, among them a wrong stated reason for the single JSON parameter (now one query shape, pinned by a test), unordered shifts, logic duplicated across the history and the export (now one home each), and a midnight flake |
| [#26](https://github.com/MrZakos/attendance/pull/26) | 7a Web app foundation | **1 blocker and 3 should-fix over two rounds**: the browser tests matched sign-in fields by an exact label that MUI writes with a required mark (already fixed when the review arrived); `//index.html` served the page template without its policy; the `/assets/` exemption also lifted the per-address cap on requests in flight; the return path turned `/.//elsewhere` into `//elsewhere`. Plus 11 minor points, among them undeclared ETags, `next` as a free string and a swallowed sign-out failure. The owner approved the German and English screenshots before the merge |
| [#27](https://github.com/MrZakos/attendance/pull/27) | 7b Sign-in and operator | **3 should-fix over two rounds**: turning on the authenticator app and saving a passkey skipped the confirmation, so a set-up past the 10-minute window got stuck; the confirmation looped for people whose only second step is a passkey; focus was lost on step changes, and server refusals in helper text were not announced. Plus 16 minor points, among them WebAuthn refusals shown as "the server cannot be reached" and overlapping dialogs. The owner approved the German and English screenshots before the merge |
| [#32](https://github.com/MrZakos/attendance/pull/32) | 7c-1 Employee screens | **2 blockers and 5 should-fix over two rounds**: a clock key kept after a lost answer was never dropped once the state moved on, so the server, which keeps answers for 48 hours, could replay an old answer as a fresh success (the next morning's clock-in announced with no shift opened); the browser tests expected time.now (already fixed when the review arrived); a second tap during the status refetch turned a success into "already clocked in"; a crafted far-future date froze the tab; reads retried twice, not once; a manager-entered start read "time from manual"; a key marked known after a 503 could carry a later lost success past every status read. Plus 15 minor points. The owner approved the German and English screenshots before the merge |
| [#35](https://github.com/MrZakos/attendance/pull/35) | 7c-2 Manager screens | **3 should-fix over four rounds**: after a stale version the form showed times it would not save; the add dialog could save for a former employee it did not show; the person picker showed its built-in English texts. Plus 22 minor points (focus and screen-reader details, half-typed times, the list fetched again after an uncertain outcome), one left as is with the reviewer's agreement. The owner approved the German and English screenshots before the merge |
| [#36](https://github.com/MrZakos/attendance/pull/36) | 7d-1 Admin's employees and import | **7 should-fix over three rounds**: a confirmed deactivation could send a reactivation after a reload; a status change that stopped half way was judged by the record alone, so the wrong actions and resets were offered; a repeated message did not take the focus; a file edited after it was chosen read as not UTF-8, and the same file could not be chosen again; a second import replaced the codes on screen; a lost import answer gave no hint that people may have been added; a limitation's wording did not match the server's retry. Plus 17 minor points, two left as is with the reviewer's agreement. **CI:** gitleaks caught a literal test password in the branch history (the branch was squashed and the password is now derived), and a 502 race on oversized sign-in bodies was traced to the gateway and fixed in #37. The owner approved the German and English screenshots before the merge |
| [#37](https://github.com/MrZakos/attendance/pull/37) | 7d-2 and 7d-3 The admin's last screens, the accessibility sweep and the close | **1 blocker and 2 should-fix over three rounds**: the payroll browser test could not see the reopen body, because Chromium does not report a `fetch(Request)` body (now read from the page's own record of sent bodies); the managers picker showed people without their personnel number and its buttons in English. Plus 5 minor points, all fixed: an unnamed demo action, the time sources left scripted after a test, raw UTC times in audit details, a settings refetch that could wipe typing, and an axe tag that does not exist. **CI:** the new axe sweep failed 12 tests on its first run with two problems on screens merged before (links straight inside the navigation's list, warning and info marks at 3.1:1 and 3.9:1), both fixed in the theme and the navigation with no rule left out; looking at the screenshots found notices that stayed in the old language after a switch, fixed on six pages. **G2 met** ([report](g2-report.md)). The owner chose to finish the app in this one pull request and to keep the CSV import |

## Where Claude Code added value

- **Speed with a quality bar.** Phases 0-5 in 21 pull requests and about 42 hours of elapsed time, from the first commit on 2026-11-30 to PR #21 on 2026-12-02. Each has full tests, about 700 automated tests in all, 179 of them end to end against real SQL Server and Redis containers.
- **Security depth.** Row-level security with a least-privilege login, server-side sessions, MFA and passkeys, rate limits, an OpenAPI-driven cross-company guard, and a STRIDE threat model kept current per pull request.
- **Research.** Live probes of four free time APIs before choosing D1, and checks of package versions and licences (MediatR's licence change ruled it out in D11).
- **Finding its own mistakes before the owner did.** Before any merge, the independent pull-request reviews caught 70 findings rated blocker, high, medium or should-fix up to #35 (the plan review of #15, before any code, and the design review of #21, before the code was finished, found 8 more), plus Phase 2's seven ungraded issues and many minor ones (table above).
- **Root-causing a flaky test.** It failed CI once in PR #9 and was re-run. When it failed again in PR #10, it was traced instead of re-run: the independent review found the cause after Claude Code's first fix missed (PR #11). The fix closed a real production gap, where a query could run without the company set.

## Where its output needed review, correction or a person

**Corrected through review and CI (Claude Code's own mistakes).**
- The defects in the table above were all written by Claude Code and caught before merging. The cross-database logic in 5c needed four review rounds.
- Claude Code's first fix for the flaky test was wrong. It matched the exception's `Source`, which SqlClient's rethrow loses; the reviewer proved this with a probe.
- Build-time corrections were routine: analyzer errors (unused usings, culture-sensitive string comparisons, methods over the 60-line limit). The build treats warnings as errors, so none reached a pull request.
- Two first designs needed rework after review: the manager-role update and the employee edit. Both were made retry-safe and self-repairing.

**Decided or done by a person (the owner).**
- Every product decision (D1-D12 and the later ones in `DECISIONS.md`), including the two changes to Claude Code's recommendations: D1 and D7.
- Plan approval before every phase.
- Secrets: the production Redis connection string is kept out of the repository and every document, and goes into the deployment secrets in Phase 9. Enabling TLS on Redis and rotating its password is an owner action, still open.
- The environment: when the machine ran critically low on memory during a local `aspire run` in Phase 5b, Claude Code stopped it, and the owner chose to run heavy tests in CI.

**Limits to keep in mind.**
- Since partway through Phase 5b, the end-to-end suite has run in CI only; the full local walkthrough follows Phase 5, when the developer machine has memory free.
- The reviews are another Claude Code agent, not an external review. The specification keeps a security review and a penetration test in Phase 8.

## What is not included, and why

- **Session transcripts.** They contain secrets and other private data. The plans, pull request descriptions, commit trailers, the memory snapshot and this page are the evidence instead.
- **References to the owner's other private repositories,** whose patterns the Phase 0 plan reused. They are redacted in the copied plans.
