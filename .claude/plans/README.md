# Work plans

Before each phase, Claude Code wrote a plan in plan mode and the owner approved it before any code was written. These are those plans, recovered from the session because each approval reused one plan file, and copied word for word except for references to the owner's other private repository, whose patterns Phase 0 reused: those are redacted.

| Plan | Approved |
| --- | --- |
| [Phase 0: Foundation](phase-0-foundation.md) | 2026-11-30 |
| [Phase 1: Domain rules and trusted time](phase-1-domain-and-trusted-time.md) | 2026-11-30 |
| [Phase 2: Persistence and tenant isolation](phase-2-persistence-and-isolation.md) | 2026-11-30 |
| [Phase 3: Identity and access](phase-3-identity-and-access.md) | 2026-12-01 |
| [Phase 4: Clocking API v1](phase-4-clocking-api.md) | 2026-12-01 |
| [Phase 5: Management, gateway, metrics](phase-5-management.md) | 2026-12-01 |
| [Demo accounts, one per role](demo-accounts.md) | 2026-12-01 |
| [Phase 6: Payroll samples and one person's data export](phase-6-payroll-samples-and-data-export.md) | 2026-12-02 |
| [Phase 7: The React front end, for all four roles](phase-7-frontend.md) | 2026-12-02 |
| [Key Vault in the deployment setup](key-vault.md) | 2026-12-03 |
| [Sizes and scale rules in the deployment setup](container-sizes-and-scale.md) | 2026-12-04 |
| [One-click demo sign-in on the sign-in page](demo-sign-in-buttons.md) | 2026-12-04 |
| [The first deployment with `aspire deploy`](first-deployment.md) | 2026-12-05 |
| [The README in a nutshell](readme-nutshell.md) | 2026-12-05 |

Phase 5 ships as several pull requests (5a gateway, 5b metrics, 5c-1 teams and managers, 5c-2 employees, 5c-3 resets, then the demo accounts, 5c-4, 5d-1, 5d-2, 5e-1 and 5e-2, then the Phase 5 docs). Splits and changes against a plan are stated in each pull request's description. Phase 5 met its gate in CI on 2026-12-02; the local walkthrough follows when the developer machine has memory free. Phase 6 was trimmed to the core on 2026-12-02 (no retention purge, no contract-end export or deletion) and ships as two pull requests: 6a the payroll samples (#24) and 6b one person's data export (#25). Phase 7 was planned as four pull requests and shipped as six: 7a the foundation and password sign-in (#26), 7b the second steps and the operator (#27), 7c-1 the employee's screens (#32), 7c-2 the manager's screens (#35), 7d-1 the admin's employees and import (#36), and 7d-2 with 7d-3 together, the admin's last screens, the accessibility sweep and the G2 report (#37). The project closed on 2026-12-03 as a complete, tested demo; Phases 8 and 9 were not built.
