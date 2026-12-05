# Architecture

How the parts fit together. The overview is in the [README](../README.md#architecture), with the AppHost's `Program.cs`.

## Database logins

Each process connects to SQL Server with its own login:

| Login | Role | What it may do |
| --- | --- | --- |
| `attendance_api` | `attendance_app` | Per-table grants; clock events and audit events are insert-only; no schema rights |
| `attendance_worker` | `attendance_jobs` | Reads only what its jobs need (no personnel numbers, no stored answers) and deletes expired idempotency keys; it writes shifts only through `security.FlagMissingClockOut`, which decides the sweep's rule itself |
| the owner | `dbo` | Only the migrations job: the schema, both logins and the demo accounts |

Locally these are SQL logins with generated passwords. In Azure they are database users of each app's own managed identity, created by the migrations job, whose identity is a `db_owner` member rather than `dbo`; no database password exists.

## The AppHost

[`src/Attendance.AppHost/Program.cs`](../src/Attendance.AppHost/Program.cs) starts the whole system with `aspire run`: SQL Server and Redis as containers, the migrations job, the API, the gateway, the worker, Prometheus, and, unless switched off, Grafana and the web app's dev server. With `aspire publish` it writes the Azure setup instead: Container Apps with each app's CPU, memory and number of copies, the migrations as a job, Azure SQL, which the API and the worker sign in to with their own managed identities and no password, and Key Vault with the secrets of the migrations job and the worker, the API's key role (the gateway gets none) and the key that wraps the data protection keys; the provided Redis comes in through its connection string. `aspire deploy` also builds the web app into the API's image and runs the migrations job before the API and the worker start (see [Deploying](production.md#deploying)).

The sizes and copies in that setup (owner decisions 2026-12-03; the Phase 8 load test tunes them):

| App | Runs in Azure as | CPU | Memory | Copies | Scale rules |
| --- | --- | --- | --- | --- | --- |
| Gateway | Container App, public | 0.5 | 1 GiB | 1 to 3 | HTTP: 100 concurrent requests per copy |
| API | Container App, internal | 1 | 2 GiB | 1 to 3 | HTTP: 50 concurrent requests per copy; CPU: 70% on average over the copies, of the CPU each one requests |
| Worker | Container App | 0.25 | 0.5 GiB | 1 | None: the Redis lock lets only one copy run a job anyway, and the schedule must not stop |
| Migrations | Job, started by `aspire deploy` before the API and the worker | 0.5 | 1 GiB | One run; a failed run is tried once more | None |

Azure counts concurrent requests as the requests of the past 15 seconds divided by 15. Each copy of the gateway and the API counts its rate limits on its own (see [rate limits](production.md#rate-limits)).

## Company isolation

```mermaid
flowchart LR
    request["Signed-in request"] --> company["Company taken from<br/>the session only"]
    company --> filter["EF Core query filter<br/>TenantId = company"]
    company --> session["SESSION_CONTEXT TenantId,<br/>set read-only on every<br/>connection open"]
    filter --> rls["SQL Server row-level security<br/>filter and block predicates"]
    session --> rls
    rls --> rows[("That company's rows only")]
```

A forgotten filter cannot leak data, because SQL Server checks the company again. A guard test sends another company's id to every id in the API contract and expects 404.

## A clock-in

```mermaid
sequenceDiagram
    autonumber
    actor Employee
    participant Gateway
    participant API
    participant Time as time.now or time.foo
    participant SQL as SQL Server
    Employee->>Gateway: POST /api/v1/me/clock-in with an Idempotency-Key
    Gateway->>API: forward, within the per-address limits
    API->>SQL: claim the key, or replay the stored answer
    API->>Time: the time in Europe/Zurich
    Time-->>API: the time with its offset (time.foo when time.now fails)
    API->>API: check the offset against the zone rules and the skew against the server clock
    alt no source gives a valid time
        API-->>Employee: 503 with Retry-After, nothing recorded, the attempt audited
    else a valid time
        API->>SQL: one transaction: the shift, the clock event, the audit row, the stored answer
        API-->>Employee: 201 with the recorded time
    end
```

A double tap replays the first answer, and two devices racing end at the unique index of one open shift per employee.

## A shift's life

```mermaid
stateDiagram-v2
    [*] --> Open: clock-in
    [*] --> Closed: manual shift
    Open --> Closed: clock-out within the limit, or a corrected end
    Open --> MissingClockOut: past the limit at the next clock action or by the sweep, or the employee deactivated
    MissingClockOut --> Closed: corrected end, with a reason
    Open --> Voided: void
    Closed --> Voided: void
    MissingClockOut --> Voided: void
```

No end time is ever invented: a forgotten clock-out stays flagged until a manager or admin corrects it with a reason, and the original punches stay visible in the shift's history.

## Monitoring

Monitoring during a local `aspire run`, in the dark theme:

| Aspire dashboard: the app's parts | Aspire dashboard: one clock-out, traced through the gateway, the API and the time service |
| --- | --- |
| ![The Aspire dashboard's resources: SQL Server, Redis, the API, gateway, worker, the migrator (a project that has finished), web app, Prometheus and Grafana, and the run's parameter names without their values](screens/aspire-resources.png) | ![A clock-out traced from the gateway through the API's ClockOutCommand to the time service](screens/aspire-trace.png) |
| **Aspire dashboard: the API's response times** | **Grafana: the "Attendance core metrics" dashboard** |
| ![The API's request duration chart with P50, P90 and P99](screens/aspire-metrics.png) | ![Grafana with requests per second, API response times by route, an empty rate-limit refusals panel, clock actions and time sources](screens/grafana.png) |

## Folder structure

```
attendance/
  src/
    Attendance.AppHost/            Aspire orchestration; local Prometheus and Grafana files; the Key Vault deployment setup
    Attendance.ServiceDefaults/    OpenTelemetry, health checks, resilience, forwarded headers
    Attendance.Gateway/            YARP gateway, the only public endpoint
    Attendance.Api/                Minimal API host: /auth and /api/v1 (internal)
    Attendance.Worker/             Job scheduler and the Redis job lock
    Attendance.MigrationService/   Migrations, database logins and demo accounts, then exits
  web/attendance-web/             React app (Vite, TypeScript 7, MUI); builds into the API's wwwroot
    Attendance.Application/        Handlers, ports and rules (in-house CQRS)
    Attendance.Domain/             Shifts, employees, companies, teams and time rules
    Attendance.Infrastructure/     EF Core and SQL Server security, Identity, time sources, jobs
  tests/                           Unit, architecture and end-to-end tests
  docs/                            Threat model, API contract, how Claude Code was used
  .claude/                         Work plans, reviewer brief, memory snapshot
```

The layers run Domain, then Application, then Infrastructure, and no layer depends on a host; an architecture test enforces it.
