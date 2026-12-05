# The README in a nutshell

The owner asked on 2026-12-05 for the production URL at the top of the README, for the README to be reorganised and "nutshelled", and for the repository to become public.

## Steps

1. Check the whole history before opening it: none of the deployment's secrets or identifiers (Redis host and password, subscription, tenant, operator sign-in name, resource suffixes) in any commit; CI's gitleaks already scans every commit of each branch. Then make the repository public.
2. The README keeps an overview: the production URL as the first line, a few summary bullets under the lead, Run locally (short) as the first section, the demo accounts, the app screens, the architecture diagram with the AppHost fold, Production, a short Production readiness section (what is built and tested, what paying customers still need; owner request the same day) and a documentation table.
3. Everything else moves word for word, headings one level up and links adjusted, into `docs/architecture.md`, `docs/api.md`, `docs/development.md`, `docs/production.md` and `docs/status.md`.
4. Check that every relative link and anchor resolves, and that no line of the old README is lost except the ones rewritten on purpose (the lead, section openings and the documentation table).
5. Keep what tests require: the demo names and passwords (`DemoAccountTests`) and exactly one AppHost fold (`ReadmeTests`).
6. CLAUDE.md, DECISIONS.md, `docs/claude-code.md` and the specification's section 7 follow.

## Not in it

- The Azure portal screenshot the owner asked for: it waits for the image as a file, cropped to the resource list.
- Setting up CodeQL, which is free now that the repository is public.
