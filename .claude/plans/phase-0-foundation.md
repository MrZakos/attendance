<!-- Approved by the owner in Claude Code plan mode on 2026-11-30. Copied unchanged except for redacted paths to another private repository. -->

# Phase 0 - Foundation for the Employee Attendance System

## Context

The specification was agreed on 2026-11-30 (Claude Doc https://claude.ai/artifact/2Bn8VRswC8dcU11gqaxbWB; summary page https://claude.ai/artifact/CeLc34fqBNeBV499VAE8mo), and all twelve decisions are answered, so gate G0 is passed. You chose to start Phase 0 now, in `C:\Dev\attendance`, with a private GitHub repository and one pull request per phase.

Phase 0 builds the skeleton that every later phase plugs into, and adds no business features. When it is done there is one pull request in which:
- `dotnet build` (warnings as errors) and `dotnet test` pass, locally and in CI;
- the Aspire AppHost starts SQL Server and Redis containers plus the API and the worker, and the API reports healthy.

## Concerns, named before any code

1. **Aspire 17 needs the Aspire CLI to build the AppHost.** It takes the dashboard and DCP from the installed CLI bundle (ASPIRE013). Aspire CLI 17.0.0 is installed locally. CI installs `Aspire.Cli` at the AppHost's own `Aspire.Hosting.AppHost` version before building, the same way the owner's other backend does in the owner's existing Aspire backend (a private repository, path redacted).
2. **The local `dotnet new` Aspire templates are stale (13.1.2).** They would produce the deprecated `Aspire.AppHost.Sdk` format, whose ASPIRE012 warning fails a warnings-as-errors build. I write the projects by hand in the Aspire 17 format of the owner's existing Aspire backend (a private repository, path redacted): `Microsoft.NET.Sdk`, `Aspire.Hosting.AppHost` and `Aspire.Hosting.Dotnet`, with projects added by `AddDotnetProject`.
3. **No comments in code** (your guideline). Boilerplate comments are left out, and intent goes into names.
4. **The production Redis secret is not used yet.** Phase 0 uses only the local Redis container. In publish mode the AppHost reads `ConnectionStrings:redis` from a secret parameter, which is set at deployment in Phase 9. The connection string you pasted is never written to the repository.
5. **Docker and the SQL Server image.** Docker must be running, the SQL Server image is large, and the first end-to-end run takes minutes.
6. **Test runner.** xUnit v3 test projects run through `dotnet test` with the VSTest adapter. I check each package version on NuGet at implementation time, as I did for the spec.
7. **GitHub.** Creating the private repository and pushing are the outward actions you approved. CodeQL and GitHub secret scanning need paid Advanced Security on private repositories, so CI runs gitleaks instead.

## Repository layout after Phase 0

```
C:\Dev\attendance
  .gitattributes  .gitignore  .editorconfig  global.json
  Directory.Build.props  Directory.Packages.props  Attendance.slnx
  README.md  CLAUDE.md  docs/threat-model.md
  .github/workflows/ci.yml  .github/actions/install-aspire-cli/action.yml  .github/dependabot.yml
  src/Attendance.AppHost  src/Attendance.ServiceDefaults
  src/Attendance.Domain  src/Attendance.Application  src/Attendance.Infrastructure
  src/Attendance.Api  src/Attendance.Worker
  tests/Attendance.Architecture.Tests  tests/Attendance.EndToEnd.Tests
```

Three things arrive with their own phases: the MigrationService (P2), the Domain and Application unit-test projects with their first tests (P1), and the React app (P7).

## Steps

1. **Bootstrap the repository**
   - `git init -b main` in `C:\Dev\attendance`.
   - `gh repo create MrZakos/attendance --private --source . --remote origin`.
   - First commit on `main`: `.gitattributes` (`* text=auto eol=lf`), `.gitignore` (.NET and Node), and `README.md`. Push `main`, then branch to `phase-0-foundation`.
2. **Build configuration**
   - `global.json`: SDK 11.0.100, `rollForward: latestFeature`, the same pin as the owner's other backend.
   - `Directory.Build.props`: `net11.0`, nullable and implicit usings on, warnings as errors, `AnalysisLevel latest-recommended`, code style enforced in build, `InvariantGlobalization`, and Meziantou.Analyzer 3.0.343. Runtime async stays off until the Phase 8 load test, as the spec says.
   - `Directory.Packages.props`: central package versions, holding only what Phase 0 uses.
   - `.editorconfig`: file-scoped namespaces and naming rules.
3. **AppHost** (`src/Attendance.AppHost/Program.cs`), following the sketch in section 2 of the spec, without migrations and the web app for now:
   - `AddAzureSqlServer("sql").RunAsContainer().AddDatabase("attendance")`.
   - Redis: `AddConnectionString("redis")` in publish mode, `AddRedis("redis")` locally.
   - The API via `AddDotnetProject`, with the database reference and external HTTP endpoints.
   - The worker, with references to the database and to Redis.
4. **ServiceDefaults** (`AddServiceDefaults`, `MapDefaultEndpoints`), reusing the pattern of the owner's existing Aspire backend (a private repository, path redacted) without its Prometheus and project-specific parts:
   - OpenTelemetry logs and metrics (ASP.NET Core, HttpClient and runtime instrumentation), with tracing only when an OTLP endpoint is configured.
   - Single-line console logs, and no `Server` header.
   - A "live" self health check, with `/health` and `/alive` mapped.
   - Service discovery, and the standard resilience handler with retries disabled for unsafe methods.
5. **API host** (`Program.cs`):
   - Service defaults, Problem Details with an exception handler.
   - Asp.Versioning.Http 10.2.3 with the URL segment and an empty v1 route group.
   - The built-in OpenAPI document with Asp.Versioning.OpenApi 10.2.3, and the Scalar UI in Development only.
   - No business endpoints yet.
6. **Worker host:** service defaults plus the Aspire Redis client, which brings its own health check. The job locks use it from Phase 5.
7. **Domain, Application and Infrastructure:** empty projects wired Domain, then Application, then Infrastructure, so the layer rules hold from day one.
8. **Tests**
   - `Attendance.Architecture.Tests` (xUnit v3, checked through referenced assemblies):
     - Domain references no other solution assembly.
     - Application references Domain only, with no EF Core or ASP.NET Core.
     - Infrastructure never references a host.
   - `Attendance.EndToEnd.Tests` (Aspire.Hosting.Testing 17.0.0, in the fixture pattern of the owner's existing Aspire backend (a private repository, path redacted), xUnit v3 style):
     - It starts the AppHost and waits for `api` and `worker` to be healthy.
     - It asserts that `GET /health` on the API returns 200 `Healthy`.
9. **CI** (`.github/workflows/ci.yml`), on pull requests and on pushes to `main`, on ubuntu-latest:
   - `actions/checkout@v7`, then `actions/setup-dotnet@v6` from global.json.
   - The Aspire CLI install action, which reads the AppHost version from `Directory.Packages.props`.
   - Restore, Release build, then all tests (the runner has Docker).
   - A gitleaks scan with a pinned release.
   - `dependabot.yml` keeps NuGet packages and Actions up to date.
10. **Docs**
    - `README.md`: what the system is, links to the spec and summary, prerequisites (.NET SDK 11.0.100, Aspire CLI 17.0.0, Docker, and Node 24 through `nvm use 24.14.0` from Phase 7), and how to run and test.
    - `CLAUDE.md`: no code comments; secrets only in user secrets or deployment secrets; the spec doc is the source of truth; plan first; one pull request per phase; verify before claiming.
    - `docs/threat-model.md`: a STRIDE table covering clocking, corrections, exports, operator access, the time sources and Redis, with the mitigations the spec defines.
11. **Ship:** commit with the message from a file, push, and `gh pr create`. When CI is green, squash-merge and delete the branch, following the owner's rule to merge verified pull requests yourself. Then report.

## Verification

- `dotnet build -c Release` gives 0 warnings and 0 errors.
- `dotnet test -c Release`: the architecture tests pass. The end-to-end test starts SQL Server and Redis through Aspire, and gets 200 `Healthy` from the API, with the worker healthy (its Redis and SQL checks).
- The CI run on the pull request is green, including the Aspire CLI install and the end-to-end test.
- gitleaks passes, and the repository contains no Redis connection string or password.

## Not in Phase 0

- No domain model, schema, migrations, accounts, endpoints or React app; those come in Phases 1 to 7.
- No Azure resources, and no use of the provided production Redis; that comes in Phase 9.
