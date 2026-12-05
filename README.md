# Attendance

[![CI](https://github.com/MrZakos/attendance/actions/workflows/ci.yml/badge.svg)](https://github.com/MrZakos/attendance/actions/workflows/ci.yml)

**A multi-tenant employee attendance system in which no clock time comes from a device.** Employees clock in and out from a browser; the server takes every clock time from an external Europe/Zurich time source and stores it with its UTC offset. Many companies share one deployment, and each company's data is isolated twice: in EF Core and in SQL Server row-level security.

- **Production URL:** <https://gateway.yellowflower-4c5c8228.switzerlandnorth.azurecontainerapps.io>, the demo running in Azure ([Production](#production)). Sign in with one click as any of the [demo accounts](#demo-accounts).
- **Built with** .NET 11, Aspire 17, Minimal APIs, EF Core 11 on SQL Server, a YARP gateway, and Redis for job locks only. The browser app is React 19 with Vite, TypeScript 7 and MUI, served by the API from the same origin.
- **Where it stands:** complete as a tested demo. Phases 0 to 7 are merged, and every functional requirement passes in the browser ([G2 report](docs/g2-report.md)). About 900 .NET tests and 308 web app tests run on every pull request; 257 of the .NET tests run end to end against real SQL Server and Redis, 30 of those in Chromium, where every screen is also checked against the WCAG A and AA rules. It is a demo proof of concept, not ready for paying customers: hardening (Phase 8) and hosting (Phase 9) are the [next steps](#next-steps).
- **Read more:**
  - [Specification and implementation plan](https://claude.ai/artifact/2Bn8VRswC8dcU11gqaxbWB), the source of truth;
  - [one-page summary](https://claude.ai/artifact/CeLc34fqBNeBV499VAE8mo);
  - [DECISIONS.md](DECISIONS.md): decisions, alternatives, edge cases and limitations;
  - [docs/claude-code.md](docs/claude-code.md): how Claude Code built it, with the evidence per pull request.

## Run locally

1. **Install the prerequisites**:

   | Tool | Version | Check |
   | --- | --- | --- |
   | .NET SDK | 11.0.100, pinned in `global.json` | `dotnet --version` |
   | Aspire CLI | 17.0.0: `dotnet tool install -g Aspire.Cli --version 17.0.0`. The AppHost build takes the Aspire dashboard and DCP from it | `aspire --version` |
   | Docker | Running. Aspire starts SQL Server 2022, Redis, Prometheus and Grafana as containers. SQL Server needs at least 2 GB of memory | `docker version` |
   | Node | 24.22.3, pinned in `web/attendance-web/.nvmrc` (with nvm: `nvm install 24.22.3`, then `nvm use 24.22.3`). `aspire run` installs the app's packages with `npm ci` and starts its dev server with the Node on PATH. It checks that Node against `engines.node` in the app's `package.json` first, and a Node outside that range, or none, stops it at once with a message saying what it found. To keep another version as the machine-wide one, put 24.22.3 first on PATH in that terminal only, for example `$env:Path = "$env:NVM_HOME\v24.22.3;$env:Path"` in PowerShell with nvm for Windows | `node --version` |

2. **Clone and start**:

   ```
   git clone https://github.com/MrZakos/attendance.git
   cd attendance
   aspire run
   ```

   The first start pulls the container images and takes a few minutes. The terminal prints the link to the Aspire dashboard.

3. **What starts**: the dashboard shows `sql`, `redis`, `migrations`, `api`, `gateway`, `worker`, `web`, `prometheus` and `grafana`.
   - The app opens at http://localhost:5173: `web` is the Vite dev server, and it forwards `/api` and `/auth` to the gateway. The gateway serves the built app too once `npm run build` has run in `web/attendance-web` before the API started (restart `api` after the first build); until then it answers `/` with 404 `web-app-not-built`. To start without the dev server, set the environment variable `Web__DevServer=false` first.
   - `migrations` applies the schema, prepares the API's and the worker's database logins and the [demo accounts](#demo-accounts), then finishes. The API and the worker start after it, and the gateway after the API.
   - Browsers and clients use the gateway, http://localhost:5080; the API itself is internal.
   - The API's health check, which includes the database, is at http://localhost:5180/health; the gateway's own `/health` on port 5080 checks only the gateway.
   - The Scalar page at http://localhost:5080/scalar lists the endpoints, and the published contract is [`docs/openapi/v1.json`](docs/openapi/v1.json).
   - Grafana opens from its link on the dashboard, with the "Attendance core metrics" dashboard: requests, response times, rate-limit refusals, clock actions by outcome, time-source health, job runs and the shifts the sweep flagged.
4. **Secrets**: the AppHost generates the SQL passwords, the operator's activation code (`operator-activation-code`) and Grafana's admin password (`grafana-admin-password`) as parameters. The dashboard shows them. Aspire keeps them in `%USERPROFILE%\.aspire\secrets\<UserSecretsId>\Development.json`, not in `dotnet user-secrets`.
5. **Sign in**: the [demo accounts](#demo-accounts) work at once, in the app at http://localhost:5080 or through the API. The real first operator is created by `migrations` too:
   1. Activate `operator@platform` on the app's activation page (`/activate`) with the `operator-activation-code`, or with `POST /auth/activate`.
   2. Sign in; the app then sets up the second step, an authenticator app or a passkey. Through the API: `POST /auth/sign-in`, then `/auth/mfa/authenticator` or `/auth/passkeys`.

   Every POST, PUT, PATCH and DELETE needs the token from `GET /auth/antiforgery` in the `X-XSRF-TOKEN` header, with the cookies kept between calls. The token belongs to the signed-in user, so fetch it again after signing in. An authenticator app can be enrolled with plain HTTP calls; a passkey needs a WebAuthn client, such as a browser.
6. **Stop** with Ctrl+C.

## Screens

The app in English. The first four are desktop screenshots from the browser tests, which also take every screen in German and on a phone. The month calendar, on a desktop and a phone, shows sample times that a one-off Playwright script outside the repository gave to the web app in place of the API.

| Employee: the clock | Manager: the team's shifts |
| --- | --- |
| ![The clock after clocking in](docs/screens/clock.png) | ![A team's shifts with their marks](docs/screens/team-shifts.png) |
| **Company admin: the audit log** | **Platform operator: the companies** |
| ![The audit log with names](docs/screens/audit-log.png) | ![The operator's companies](docs/screens/companies.png) |
| **Employee: the timesheet's month calendar** | **The same month on a phone** |
| ![November 2026 as a month calendar: each worked day's hours, a missing clock-out on the 17th, a voided shift beside its replacement on the 24th, and the chosen 18th's two shifts below](docs/screens/timesheet-month.png) | ![The same November calendar on a 390 px wide phone, each day as tall as its row](docs/screens/timesheet-month-phone.png) |

Monitoring during a local `aspire run`, in the dark theme:

| Aspire dashboard: the app's parts | Aspire dashboard: one clock-out, traced through the gateway, the API and the time service |
| --- | --- |
| ![The Aspire dashboard's resources: SQL Server, Redis, the API, gateway, worker, migrations job, web app, Prometheus and Grafana, and the run's parameter names without their values](docs/screens/aspire-resources.png) | ![A clock-out traced from the gateway through the API's ClockOutCommand to the time service](docs/screens/aspire-trace.png) |
| **Aspire dashboard: the API's response times** | **Grafana: the "Attendance core metrics" dashboard** |
| ![The API's request duration chart with P50, P90 and P99](docs/screens/aspire-metrics.png) | ![Grafana with requests per second, API response times by route, an empty rate-limit refusals panel, clock actions and time sources](docs/screens/grafana.png) |

## Architecture

The gateway is the only public endpoint. The API is internal, serves the browser app and writes the attendance data; the worker runs the scheduled jobs; Redis holds only the locks that keep each job to one run at a time.

```mermaid
flowchart LR
    client["Browser or API client"] --> gateway["Gateway (YARP)<br/>rate limits, size and time limits,<br/>security headers"]
    gateway --> api["API<br/>/auth, /api/v1 and the web app"]
    api -->|attendance_api| sql[("SQL Server<br/>row-level security")]
    api --> timenow["time.now"]
    api -. fallback .-> timefoo["time.foo"]
    worker["Worker<br/>missing clock-out sweep,<br/>idempotency cleanup"] -->|attendance_worker| sql
    worker --> redis[("Redis<br/>job locks only")]
    migrations["Migrations job"] -->|owner| sql
    api -. metrics .-> prometheus["Prometheus (local)"]
    gateway -. metrics .-> prometheus
    worker -. metrics .-> prometheus
    prometheus --> grafana["Grafana (local)"]
```

Each process connects to SQL Server with its own login:

| Login | Role | What it may do |
| --- | --- | --- |
| `attendance_api` | `attendance_app` | Per-table grants; clock events and audit events are insert-only; no schema rights |
| `attendance_worker` | `attendance_jobs` | Reads only what its jobs need (no personnel numbers, no stored answers) and deletes expired idempotency keys; it writes shifts only through `security.FlagMissingClockOut`, which decides the sweep's rule itself |
| the owner | `dbo` | Only the migrations job: the schema, both logins and the demo accounts |

Locally these are SQL logins with generated passwords. In Azure they are database users of each app's own managed identity, created by the migrations job, whose identity is a `db_owner` member rather than `dbo`; no database password exists.

### The AppHost

[`src/Attendance.AppHost/Program.cs`](src/Attendance.AppHost/Program.cs) starts the whole system with `aspire run`: SQL Server and Redis as containers, the migrations job, the API, the gateway, the worker, Prometheus, and, unless switched off, Grafana and the web app's dev server. With `aspire publish` it writes the Azure setup instead: Container Apps with each app's CPU, memory and number of copies, the migrations as a job, Azure SQL, which the API and the worker sign in to with their own managed identities and no password, and Key Vault with the secrets of the migrations job and the worker, the API's key role (the gateway gets none) and the key that wraps the data protection keys; the provided Redis comes in through its connection string. `aspire deploy` also builds the web app into the API's image and runs the migrations job before the API and the worker start (see [Deploying](#deploying)).

The sizes and copies in that setup (owner decisions 2026-12-03; the Phase 8 load test tunes them):

| App | Runs in Azure as | CPU | Memory | Copies | Scale rules |
| --- | --- | --- | --- | --- | --- |
| Gateway | Container App, public | 0.5 | 1 GiB | 1 to 3 | HTTP: 100 concurrent requests per copy |
| API | Container App, internal | 1 | 2 GiB | 1 to 3 | HTTP: 50 concurrent requests per copy; CPU: 70% on average over the copies, of the CPU each one requests |
| Worker | Container App | 0.25 | 0.5 GiB | 1 | None: the Redis lock lets only one copy run a job anyway, and the schedule must not stop |
| Migrations | Job, started by `aspire deploy` before the API and the worker | 0.5 | 1 GiB | One run; a failed run is tried once more | None |

Azure counts concurrent requests as the requests of the past 15 seconds divided by 15. Each copy of the gateway and the API counts its rate limits on its own (see Rate limits).

<details>
<summary>The whole <code>Program.cs</code></summary>

```csharp
using System.Globalization;
using Aspire.Hosting.Azure;
using Aspire.Hosting.Pipelines;
using Azure.Core;
using Attendance.AppHost;
using Azure.Provisioning;
using Azure.Provisioning.AppContainers;
using Azure.Provisioning.Expressions;
using Azure.Provisioning.KeyVault;
using Azure.Provisioning.Sql;

const string DatabaseName = "attendance";
const string ApiConnectionName = "attendance-api";
const string ApiLoginName = "attendance_api";
const string WorkerConnectionName = "attendance-worker";
const string WorkerLoginName = "attendance_worker";
const string PrometheusSetting = "Observability__PrometheusOtlpEndpoint";
const string OperatorActivationCodeSetting = "Platform__Operator__ActivationCode";
const string KeyVaultKeyIdSetting = "DataProtection__KeyVaultKeyId";
const string PasskeyServerDomainSetting = "Auth__PasskeyServerDomain";
const string EnvironmentDomainOutput = "AZURE_CONTAINER_APPS_ENVIRONMENT_DEFAULT_DOMAIN";
const string ContainerAppsDataProtection = "AutoConfigureDataProtection";
const string DatabaseRegion = "italynorth";
const int WebDevServerPort = 5173;
const string WebAppDirectory = "../../web/attendance-web";
const int GatewayAndApiMaxReplicas = 3;

var builder = DistributedApplication.CreateBuilder(args);

IResourceBuilder<IResourceWithConnectionString> redis = builder.ExecutionContext.IsPublishMode
    ? builder.AddConnectionString("redis")
    : builder.AddRedis("redis");

IResourceBuilder<SqlServerServerResource>? localSqlServer = null;
var sql = builder.AddAzureSqlServer("sql")
    .RunAsContainer(container => localSqlServer = container);
var database = sql.AddDatabase(DatabaseName);

var operatorSignInName = builder.AddParameter("operator-sign-in-name", new ConfigurableDefault("operator@platform"));
var operatorActivationCode = builder.AddParameter(
    "operator-activation-code",
    new GenerateParameterDefault { MinLength = 20, Lower = false, Special = false, MinUpper = 1, MinNumeric = 1 },
    secret: true,
    persist: true);

var demoAccounts = builder.AddParameter("demo-accounts", new ConfigurableDefault("true"));

var migrations = builder.AddDotnetProject("migrations", "../Attendance.MigrationService/Attendance.MigrationService.csproj")
    .WithReference(database)
    .WithEnvironment("Platform__Operator__SignInName", operatorSignInName)
    .WithEnvironment("Demo__Enabled", demoAccounts)
    .WaitFor(database);

var api = builder.AddDotnetProject("api", "../Attendance.Api/Attendance.Api.csproj")
    .WaitForCompletion(migrations)
    .WithEnvironment("Demo__Enabled", demoAccounts)
    .WithHttpHealthCheck("/health")
    .DisableForwardedHeaders();

var gateway = builder.AddDotnetProject("gateway", "../Attendance.Gateway/Attendance.Gateway.csproj")
    .WithReference(api)
    .WaitFor(api)
    .WithHttpHealthCheck("/health")
    .WithExternalHttpEndpoints()
    .DisableForwardedHeaders();

var worker = builder.AddDotnetProject("worker", "../Attendance.Worker/Attendance.Worker.csproj")
    .WaitForCompletion(migrations);

if (localSqlServer is { Resource: var sqlServer })
{
    var loginPassword = new GenerateParameterDefault { MinLength = 24, Special = false, MinLower = 1, MinUpper = 1, MinNumeric = 1 };
    var apiPassword = builder.AddParameter("sql-api-password", loginPassword, secret: true, persist: true);
    var workerPassword = builder.AddParameter("sql-worker-password", loginPassword, secret: true, persist: true);
    var passkeyServerDomain = builder.AddParameter("passkey-server-domain", new ConfigurableDefault("localhost"));

    api.WithEnvironment(PasskeyServerDomainSetting, passkeyServerDomain);
    worker.WithReference(redis).WaitFor(redis);
    migrations
        .WithEnvironment(OperatorActivationCodeSetting, operatorActivationCode)
        .WithEnvironment("Database__ApiLogin__Name", ApiLoginName)
        .WithEnvironment("Database__ApiLogin__Password", apiPassword)
        .WithEnvironment("Database__WorkerLogin__Name", WorkerLoginName)
        .WithEnvironment("Database__WorkerLogin__Password", workerPassword);
    var sqlEndpoint = sqlServer.PrimaryEndpoint;
    api.WithEnvironment(
        $"ConnectionStrings__{ApiConnectionName}",
        ReferenceExpression.Create(
            $"Server={sqlEndpoint.Property(EndpointProperty.IPV4Host)},{sqlEndpoint.Property(EndpointProperty.Port)};Database={DatabaseName};User ID={ApiLoginName};Password={apiPassword};TrustServerCertificate=true"));
    worker.WithEnvironment(
        $"ConnectionStrings__{WorkerConnectionName}",
        ReferenceExpression.Create(
            $"Server={sqlEndpoint.Property(EndpointProperty.IPV4Host)},{sqlEndpoint.Property(EndpointProperty.Port)};Database={DatabaseName};User ID={WorkerLoginName};Password={workerPassword};TrustServerCertificate=true"));
}
else
{
    var aca = builder.AddAzureContainerAppEnvironment("aca");
    sql.ConfigureInfrastructure(infra => PlaceDatabase(infra, new AzureLocation(DatabaseRegion)));
    var vault = builder.AddAzureKeyVault("vault");
    var dataProtectionKey = builder.AddBicepTemplate("data-protection-key", "data-protection-key.bicep")
        .WithParameter("keyVaultName", vault.Resource.NameOutputReference);
    var apiIdentity = builder.AddAzureUserAssignedIdentity("api-identity");
    var workerIdentity = builder.AddAzureUserAssignedIdentity("worker-identity");

    migrations
        .WithEnvironment(OperatorActivationCodeSetting, VaultSecret(vault, operatorActivationCode))
        .WithEnvironment("Database__ApiLogin__Name", ApiLoginName)
        .WithEnvironment("Database__ApiLogin__ClientId", apiIdentity.Resource.ClientId)
        .WithEnvironment("Database__WorkerLogin__Name", WorkerLoginName)
        .WithEnvironment("Database__WorkerLogin__ClientId", workerIdentity.Resource.ClientId)
        .WithRoleAssignments(vault, KeyVaultBuiltInRole.KeyVaultSecretsUser)
        .PublishAsAzureContainerAppJob((_, job) =>
        {
            Size(job.Template.Containers, cpu: 0.5, memory: "1Gi");
            job.Configuration.ManualTriggerConfig = new JobConfigurationManualTriggerConfig { Parallelism = 1, ReplicaCompletionCount = 1 };
            job.Configuration.ReplicaRetryLimit = 1;
        });
    api
        .WithAzureUserAssignedIdentity(apiIdentity)
        .WithEnvironment(KeyVaultKeyIdSetting, dataProtectionKey.GetOutput("keyId"))
        .WithEnvironment(PasskeyServerDomainSetting, ReferenceExpression.Create($"{gateway.Resource.Name}.{aca.GetOutput(EnvironmentDomainOutput)}"))
        .TrustingContainerAppsProxies(ContainerAppsProxies.ApiSection, ContainerAppsProxies.ApiHops)
        .WithRoleAssignments(vault, KeyVaultBuiltInRole.KeyVaultCryptoServiceEncryptionUser)
        .PublishAsAzureContainerApp((infra, app) =>
        {
            WithoutPlatformDataProtection(app);
            ConnectWithManagedIdentity(infra, app, ApiConnectionName, sql, apiIdentity);
            Size(app.Template.Containers, cpu: 1, memory: "2Gi");
            Scale(app.Template.Scale, GatewayAndApiMaxReplicas, ConcurrentRequestsRule(perCopy: 50), CpuRule(percent: 70));
        });
    gateway
        .TrustingContainerAppsProxies(ContainerAppsProxies.GatewaySection, ContainerAppsProxies.GatewayHops)
        .PublishAsAzureContainerApp((_, app) =>
        {
            WithoutPlatformDataProtection(app);
            Size(app.Template.Containers, cpu: 0.5, memory: "1Gi");
            Scale(app.Template.Scale, GatewayAndApiMaxReplicas, ConcurrentRequestsRule(perCopy: 100));
        });
    worker
        .WithAzureUserAssignedIdentity(workerIdentity)
        .WithEnvironment($"ConnectionStrings__{redis.Resource.Name}", VaultConnectionString(vault, redis))
        .WithRoleAssignments(vault, KeyVaultBuiltInRole.KeyVaultSecretsUser)
        .PublishAsAzureContainerApp((infra, app) =>
        {
            WithoutPlatformDataProtection(app);
            ConnectWithManagedIdentity(infra, app, WorkerConnectionName, sql, workerIdentity);
            Size(app.Template.Containers, cpu: 0.25, memory: "0.5Gi");
            Scale(app.Template.Scale, maxReplicas: 1);
        });

    var webApp = Path.GetFullPath(Path.Combine(builder.AppHostDirectory, WebAppDirectory));
    builder.Pipeline.AddStep(WebAppBuild.StepName, context => WebAppBuild.RunAsync(webApp, context.Logger, context.CancellationToken));
    builder.Pipeline.AddStep(
        MigrationsJob.StepName,
        context => MigrationsJob.RunAsync(context, aca.GetOutput(MigrationsJob.EnvironmentIdOutput), migrations.Resource.Name),
        requiredBy: WellKnownPipelineSteps.Deploy);
    builder.Pipeline.AddPipelineConfiguration(context =>
    {
        context.GetSteps(api.Resource, WellKnownPipelineTags.BuildCompute).DependsOn(WebAppBuild.StepName);
        MigrationsJob.OrderBefore(context, aca.Resource, migrations.Resource, api.Resource, worker.Resource);
        return Task.CompletedTask;
    });
}

if (!builder.ExecutionContext.IsPublishMode)
{
    var prometheus = builder.AddContainer("prometheus", "prom/prometheus", "v3.16.0")
        .WithBindMount("observability/prometheus", "/etc/prometheus", isReadOnly: true)
        .WithArgs("--config.file=/etc/prometheus/prometheus.yml", "--web.enable-otlp-receiver", "--storage.tsdb.retention.time=7d")
        .WithHttpEndpoint(targetPort: 9090, name: "http")
        .WithHttpHealthCheck("/-/ready");
    var metrics = ReferenceExpression.Create($"{prometheus.GetEndpoint("http")}/api/v1/otlp/v1/metrics");
    api.WithEnvironment(PrometheusSetting, metrics);
    gateway.WithEnvironment(PrometheusSetting, metrics);
    worker.WithEnvironment(PrometheusSetting, metrics);

    if (!string.Equals(builder.Configuration["Web:DevServer"], "false", StringComparison.OrdinalIgnoreCase))
    {
        await NodeRequirement.EnsureAsync(Path.GetFullPath(Path.Combine(builder.AppHostDirectory, WebAppDirectory)), CancellationToken.None);
        builder.AddViteApp("web", WebAppDirectory)
            .WithNpm(installCommand: "ci")
            .WithEndpoint("http", endpoint =>
            {
                endpoint.Port = WebDevServerPort;
                endpoint.IsProxied = false;
            })
            .WithEnvironment("ATTENDANCE_GATEWAY", gateway.GetEndpoint("http"))
            .WaitFor(gateway);
    }

    if (!string.Equals(builder.Configuration["Observability:Grafana"], "false", StringComparison.OrdinalIgnoreCase))
    {
        var grafanaPassword = builder.AddParameter(
            "grafana-admin-password",
            new GenerateParameterDefault { MinLength = 20, Special = false, MinLower = 1, MinUpper = 1, MinNumeric = 1 },
            secret: true,
            persist: true);
        builder.AddContainer("grafana", "grafana/grafana", "13.3.1")
            .WithBindMount("observability/grafana/provisioning/datasources", "/etc/grafana/provisioning/datasources", isReadOnly: true)
            .WithBindMount("observability/grafana/provisioning/dashboards", "/etc/grafana/provisioning/dashboards", isReadOnly: true)
            .WithBindMount("observability/grafana/dashboards", "/var/lib/grafana/dashboards", isReadOnly: true)
            .WithEnvironment("PROMETHEUS_URL", prometheus.GetEndpoint("http"))
            .WithEnvironment("GF_SECURITY_ADMIN_PASSWORD", grafanaPassword)
            .WithEnvironment("GF_AUTH_ANONYMOUS_ENABLED", "true")
            .WithEnvironment("GF_AUTH_ANONYMOUS_ORG_ROLE", "Viewer")
            .WithEnvironment("GF_DASHBOARDS_DEFAULT_HOME_DASHBOARD_PATH", "/var/lib/grafana/dashboards/attendance.json")
            .WithEnvironment("GF_PLUGINS_PREINSTALL_DISABLED", "true")
            .WithEnvironment("GF_ANALYTICS_REPORTING_ENABLED", "false")
            .WithEnvironment("GF_ANALYTICS_CHECK_FOR_UPDATES", "false")
            .WithEnvironment("GF_ANALYTICS_CHECK_FOR_PLUGIN_UPDATES", "false")
            .WithHttpEndpoint(targetPort: 3000, name: "http")
            .WithHttpHealthCheck("/api/health")
            .WaitFor(prometheus);
    }
}

await builder.Build().RunAsync();

static IAzureKeyVaultSecretReference VaultSecret(IResourceBuilder<AzureKeyVaultResource> vault, IResourceBuilder<ParameterResource> secret) =>
    vault.AddSecret($"{secret.Resource.Name}-secret", secret.Resource.Name, secret).Resource;

static IAzureKeyVaultSecretReference VaultConnectionString(IResourceBuilder<AzureKeyVaultResource> vault, IResourceBuilder<IResourceWithConnectionString> connection) =>
    vault.AddSecret($"{connection.Resource.Name}-secret", connection.Resource.Name, connection.Resource.ConnectionStringExpression).Resource;

static void PlaceDatabase(AzureResourceInfrastructure infra, AzureLocation region)
{
    foreach (var resource in infra.GetProvisionableResources())
    {
        if (resource is SqlServer server)
        {
            server.Location = region;
            server.Name = BicepFunction.Take(BicepFunction.Interpolate($"sql-{region.Name}-{BicepFunction.GetUniqueString(BicepFunction.GetResourceGroup().Id)}"), 63);
        }
        else if (resource is SqlDatabase database)
        {
            database.Location = region;
        }
    }
}

static void WithoutPlatformDataProtection(ContainerApp app) =>
    app.Configuration.ProvisionableProperties.Remove(ContainerAppsDataProtection);

static void ConnectWithManagedIdentity(
    AzureResourceInfrastructure infra,
    ContainerApp app,
    string connectionName,
    IResourceBuilder<AzureSqlServerResource> sql,
    IResourceBuilder<AzureUserAssignedIdentityResource> identity)
{
    var server = sql.Resource.FullyQualifiedDomainName.AsProvisioningParameter(infra);
    var clientId = identity.Resource.ClientId.AsProvisioningParameter(infra);
    app.Template.Containers.Single().Value!.Env.Add(new ContainerAppEnvironmentVariable
    {
        Name = $"ConnectionStrings__{connectionName}",
        Value = BicepFunction.Interpolate(
            $"Server=tcp:{server},1433;Database={DatabaseName};Encrypt=True;Authentication=Active Directory Managed Identity;User Id={clientId}"),
    });
}

static void Size(BicepList<ContainerAppContainer> containers, double cpu, string memory) =>
    containers.Single().Value!.Resources = new AppContainerResources { Cpu = cpu, Memory = memory };

static void Scale(ContainerAppScale scale, int maxReplicas, params ContainerAppScaleRule[] rules)
{
    scale.MinReplicas = 1;
    scale.MaxReplicas = maxReplicas;
    foreach (var rule in rules)
    {
        scale.Rules.Add(rule);
    }
}

static ContainerAppScaleRule ConcurrentRequestsRule(int perCopy) => new()
{
    Name = "concurrent-requests",
    Http = new ContainerAppHttpScaleRule { Metadata = { ["concurrentRequests"] = perCopy.ToString(CultureInfo.InvariantCulture) } },
};

static ContainerAppScaleRule CpuRule(int percent) => new()
{
    Name = "cpu",
    Custom = new ContainerAppCustomScaleRule
    {
        CustomScaleRuleType = "cpu",
        Metadata = { ["type"] = "Utilization", ["value"] = percent.ToString(CultureInfo.InvariantCulture) },
    },
};
```

</details>

### Company isolation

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

### A clock-in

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

### A shift's life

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

## Demo accounts

The system is presented as a demo proof of concept, so `aspire run` and every deployment have one ready-made account per role (owner decision, 2026-12-01). The migrations job creates them, and on every run puts them back into the state below.

| Role | Sign-in name | Password |
| --- | --- | --- |
| Platform operator | `demo@platform` | `Platform-Tour-2026` |
| Company admin of Demo AG | `admin@demo` | `Company-Tour-2026` |
| Manager of "Demo team" | `manager@demo` | `Team-Tour-2026` |
| Employee in "Demo team" | `employee@demo` | `Staff-Tour-2026` |

- **Signing in**: one click on the role's button under "Demo accounts" on the sign-in page (owner request 2026-12-04), or the password alone, for all four (owner decision 2026-12-03). The button fills in the form and sends it like a typed sign-in. The page takes the buttons from `GET /auth/demo-accounts`, which lists the four only while the demo is on and nothing once `demo-accounts` is `false`. Through the API: `POST /auth/sign-in`. That sign-in is enough for the admin's password and second-step resets of an employee too, for 10 minutes after it. Only these four accounts skip the second step: every other platform operator, company admin and manager still needs an authenticator app or a passkey, and employees need one when their company asks for it.
- **Trying a second step**: a visitor may add an authenticator app (with recovery codes) or a passkey to a demo account. An authenticator makes that account ask for its code at sign-in; a passkey is offered but the password alone still works. Changes that need a recent two-step sign-in, such as the admin's employee resets, then ask for that second step too. The next migrations run removes what visitors added.
- **Shared accounts**: each visitor gets their own session, but a password or second step one visitor changes applies to everyone on that account until the next migrations run.
- **Anyone who opens a deployment's sign-in page, or reads this README, can sign in there while the demo is on**, also as a platform operator, with one click or the password alone. That operator sees every company in a list, can create, suspend and resume any company, and can invite an admin into any company whose own admin has not activated yet. Visitors can change or break the demo; running the migrations job again, or `aspire run` locally, puts the four accounts, Demo AG and its team back, and removes any authenticator, passkey or recovery codes visitors added to them.
- **Real customers start on a fresh database with the demo off**: deploy them with the AppHost parameter `demo-accounts` set to `false`, and never switch the demo on where real companies live. Setting `false` on a demo deployment deactivates the four accounts, ends their sessions, and then suspends Demo AG and every company the platform audit records as created by the demo operator, on the next migrations run; every later run with the demo off suspends them again. Admins it invited into other companies are out of its reach. The real operator, `operator@platform`, is never a demo account. Setting it back to `true` restores the four.

## API

Business endpoints are versioned under `/api/v1`; sign-in lives under `/auth`. The full contract is [`docs/openapi/v1.json`](docs/openapi/v1.json), and a test fails when the code and that file differ.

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

## CI

| Workflow | When | What |
| --- | --- | --- |
| [CI](.github/workflows/ci.yml) | Every pull request, and pushes to `main` | The web app first: `npm ci`, Prettier, oxlint, the type check, Vitest, the check that the generated client matches the contract, and the build into the API. Then restore and build with analyzers and warnings as errors, and every test: the unit suites and the end-to-end suite against real SQL Server and Redis containers through Aspire, with the browser tests in Chromium; the screenshots are uploaded as an artifact. `aspire publish` writes the deployment Bicep, which is compiled with `az bicep build`, checked by `.github/scripts/check-published-bicep.py` and uploaded as an artifact. A gitleaks secret scan of every commit in the branch |
| [Live time sources](.github/workflows/live-time-sources.yml) | Nightly at 03:17 UTC, and on demand | The contract tests against the real time.now and time.foo |
| Dependabot | Weekly | NuGet, npm (each release at least 14 days old; no major updates of TypeScript or of `@types/node`, which follows the Node 24 runtime) and GitHub Actions updates |

Pull requests are squash-merged once CI is green and an independent review finds nothing above minor.

## Production

First deployed on 2026-12-05 with `aspire deploy` (owner decision "Fix, then deploy"). It runs the demo: the four [demo accounts](#demo-accounts) are on, so it must hold no customer data.

| Environment | Link |
| --- | --- |
| Production app | <https://gateway.yellowflower-4c5c8228.switzerlandnorth.azurecontainerapps.io> |
| Production API (`/api/v1`) | <https://gateway.yellowflower-4c5c8228.switzerlandnorth.azurecontainerapps.io/api/v1>, through the gateway; the API itself is internal |
| Staging | None yet |

Where it runs:

- **Switzerland North**, resource group `rg-attendance`: the Container Apps environment with the gateway, the API, the worker and the migrations job; Key Vault; the container registry; the log workspace.
- **Italy North (Milan)**: Azure SQL, on Aspire's free serverless offer. Azure refuses SQL servers in Switzerland North for this subscription, and Switzerland West offers none (owner 2026-12-05, "Only SQL in Milan").
- **Azure East US**: the provided Redis Cloud database, which holds only the worker's job locks.

### Deploying

From the repository root, on a machine with the Azure CLI signed in, Docker running, the Node of `.nvmrc` and the Aspire CLI 17.0.0:

```powershell
try {
    $env:Azure__SubscriptionId = "<subscription id>"
    $env:Azure__Location = "switzerlandnorth"
    $env:Azure__ResourceGroup = "rg-attendance"
    $env:ConnectionStrings__redis = "<the provided Redis connection string>"
    ${env:Parameters__operator-sign-in-name} = "<a non-default name>@platform"
    aspire deploy --apphost src/Attendance.AppHost/Attendance.AppHost.csproj --non-interactive
}
finally {
    Remove-Item Env:Azure__SubscriptionId, Env:Azure__Location, Env:Azure__ResourceGroup, Env:ConnectionStrings__redis, Env:Parameters__operator-sign-in-name -ErrorAction SilentlyContinue
}
```

The `finally` clears the values again, so a later `aspire run` or test run in the same shell does not pick up the production values.

One run does everything:

1. It builds the web app (`build-web`) and the four images.
2. It provisions the identities, Key Vault, the environment, Azure SQL and the migrations job.
3. It starts the migrations job and waits for it (`run-migrations`). A failed run stops the deploy, so the API and the worker keep their previous images. It refuses to start while an earlier run is still going, and stops its own run when the deploy stops waiting.
4. It updates the API, the worker and the gateway.

Things to know:

- **Saved values.** The first run saves every value in `%USERPROFILE%\.aspire\deployments\<hash>\`. Later runs reuse them, and a saved value wins over environment variables and command-line arguments. To change one, edit the saved state (CLAUDE.md, Phase 9).
- **The operator.** Keep the sign-in name out of the repository. It counts only on the run that creates the operator, and outside Development the migrator refuses the default `operator@platform`, so a forgotten name fails the deploy before the API and the worker update. The activation code is the Key Vault secret `operator-activation-code`. Sign in with the name and the code once, then set a password and a second step.
- **The database pause.** The free database pauses for the rest of the month when its allowance runs out, an estimated two to three days into each month. Setting the database's `freeLimitExhaustionBehavior` to `BillOverUsage` keeps it running and bills the usage over the allowance.

## Production readiness

The system is **complete as a tested demo, and not ready for paying customers yet**. The core protections are built and tested: company isolation, accounts with MFA, server-side sessions and rate limits. Hardening and hosting are the [next steps](#next-steps), Phases 8 and 9 of the specification.

### Implemented in the code, and tested

- **Company isolation:** the EF Core query filter plus SQL Server row-level security, least-privilege database logins, and a guard test that checks every id in the API contract answers 404 for another company.
- **Accounts:** built-in ASP.NET Core Identity, server-side sessions, MFA with authenticator apps, passkeys and recovery codes, lockout, one-time activation codes, operator flows.
- **Clocking:** two external Zurich time sources only, with validation, provider health, idempotency keys and correct DST handling.
- **Management:** adding employees one by one or by CSV import, listing, editing, deactivating and reactivating them; password and authenticator resets; teams and managers; manual shifts, corrections and voids with their history; who is clocked in now and team shifts with their marks.
- **Missing clock-outs:** flagged at the person's next clock action, by a clock-out past the limit, at once when the person is deactivated, or by the worker's sweep, which runs every 5 minutes and flags shifts past the limit plus 2 minutes; never closed with an invented time.
- **Background jobs:** a worker with its own least-privilege database login flags shifts nobody clocked out of and removes expired idempotency keys; a Redis lock keeps two copies of the worker from running the same job at once.
- **Audit:** an append-only audit log for clock actions, corrections, company changes, sign-ins and security events, which company admins read page by page.
- **Payroll samples:** month status, lock, reopen and a CSV or XLSX export at their real paths, so the front end can be built against them; they store nothing (owner decision 2026-12-02).
- **Data export:** one person's records as a JSON file for an access request: company admins only, audited, never a secret.
- **Front door:** a YARP gateway as the only public endpoint, with [rate limits](#rate-limits) per client address, limits on requests in flight, body size and time, and trusted forwarded headers.
- **Secrets:** in the deployment every secret (the operator activation code and the Redis connection string) sits in Key Vault and reaches its app as a reference read with that app's own managed identity; each app gets its own role assignment, but it covers the whole vault, so any app with access can read every secret (an owner decision); the API only wraps keys, and the gateway has no access. The database needs no secret: the API and the worker sign in with their managed identities. A Key Vault key wraps the data protection key ring. CI publishes the Bicep and checks it on every pull request.
- **Security headers:** a self-only Content Security Policy with a fresh nonce on every page and `frame-ancestors 'none'`, `X-Content-Type-Options: nosniff` on every answer, and HSTS outside Development.
- **Web app (Phase 7):** the employee's clock (one tap, the time service's time, a running timer, missing clock-outs), timesheet (a month calendar by default, with each day's time and marks and the chosen day's shifts below, and day and week views) and each shift's history with every change, who made it and why; the manager's team pages: who is clocked in now, the team's shifts by team, person and mark, and adding, correcting and voiding shifts with a reason, asking which time is meant in the hour that repeats when the clocks go back; the admin's employee list by team and status, adding a person with the activation code shown once, editing the name and team, deactivating and reactivating, password and second-step resets, the data export download, and the CSV import with a template and a report of every refused line; the admin's teams with their managers, the company settings, the audit log with names, filters and links to the shifts and people, and the payroll samples with lock, reopen and both downloads; sign-in with an authenticator code, a recovery code or a passkey; activation; setting up the second step with the recovery codes shown once; the account page with passkeys and new recovery codes; a sign-in again before sensitive changes; the operator's companies with invitations, suspend and resume. In German and English, installable from the browser, with a client generated from the API contract.
- **Accessibility:** every screen the browser tests capture, in both languages on a phone and a desktop, passes axe-core's WCAG 2.0, 2.1 and 2.2 A and AA rules.
- **Demo:** one documented account per role, put back into its documented state by every migrations run, and switched off with one parameter.
- **Observability:** health checks, OpenTelemetry to the Aspire dashboard, and a local Prometheus and Grafana dashboard.
- **CI on every pull request:** a build with analyzers and warnings as errors; about 900 .NET tests, 257 of them end to end against real SQL Server and Redis, and 308 web app tests; a secret scan. The live time-source contract tests run nightly and on demand.
- **Security documentation:** a [STRIDE threat model](docs/threat-model.md) and a [decision record](DECISIONS.md).

### Rate limits

The gateway limits each client address before anything reaches the API. The API adds the limits only it can apply, because only it knows who is signed in. A rate limit answers 429 with the problem code `rate-limited` and a `Retry-After` header. The numbers below are defaults; the bullets under the table say which settings change them and which are fixed in code. The gateway's own `/health` and `/alive` are outside the rate and in-flight limits.

| Where | Counted per | Limit | When it is reached |
| --- | --- | --- | --- |
| Gateway | Client address (IPv4, or IPv6 /64) | Every request: a bucket of 600 that refills by 10 a second; reading the app's `/assets/` (GET or HEAD) costs nothing | 429 |
| Gateway | Client address | 50 requests in flight at once, assets included | 429 |
| Gateway | All clients together | 1,000 requests in flight at once | 429 |
| Gateway | Request | Body up to 1 MB, and 64 KB under `/auth`; an upload must send at least 1 KB a second after its first 5 seconds; gRPC bodies are not accepted | 413 `request-too-large`; a slower upload is cut off; 415 `unsupported-media-type` |
| Gateway | Request | 30 seconds, and 3 minutes for the CSV import | 504 `gateway-timeout` |
| API | Client address | Sign-in steps, activation and passkey sign-in options: 60 a minute | 429 |
| API | Signed-in person | Clock-in and clock-out: 30 a minute | 429 |
| API | Company | Clock-in and clock-out: 1,200 a minute | 429 |
| Accounts | Account | 5 wrong passwords, authenticator or recovery codes, or activation codes in a row block the password, the code steps and activation for 15 minutes; a passkey still signs in | 401 `invalid-credentials`, as for a wrong password; activation answers 400 `activation-code-invalid` |

- **Settings:**
  - `Gateway:RateLimits` (`TokensPerAddress`, `TokensPerPeriod`, `TokenPeriod`, `ConcurrentRequestsPerAddress`, `ConcurrentRequests`, `MaxRequestBodyBytes`, `MinRequestBodyBytesPerSecond`, `RequestTimeout`, `ImportRequestTimeout`);
  - `Auth:SignInAttemptsPerMinute`;
  - `Clocking:ActionsPerUserPerMinute` and `Clocking:ActionsPerCompanyPerMinute`.
- **The 64 KB sign-in limit** is a constant shared by the gateway and the API (`SignInRequests`).
- **Fixed in code:** the lockout (`AccountsRegistration`), the 5-second upload grace period (`GatewayRegistration`) and the one-minute windows of the API's limits.
- **Each running copy keeps its own rate and in-flight counters in memory** (not in Redis), so N copies of the gateway or the API allow N times those numbers. The deployment setup runs 1 to 3 copies of each, so at most 3 times. The Phase 8 load test tunes them. The lockout count is stored with the account in the database, so every copy shares it; the body and time limits apply to each request.

### Next steps

The app is finished as a demo (owner decision 2026-12-03). What stands between it and paying customers:

| Area | What is missing | Phase |
| --- | --- | --- |
| Demo accounts | Start real customers on a fresh database with `demo-accounts` set to `false`. While the demo runs its credentials are public, also for a platform operator, and switching it off cannot reach admins that operator invited into other companies | Before real customers |
| Payroll | A real month lock and export: the endpoints answer with samples (owner decision 2026-12-02) | Not planned |
| Retention | No purge: records are kept, and the company's retention setting has no effect (owner decision 2026-12-02) | Not planned |
| Contract end | No export or deletion of a company's data when a customer leaves; it is done by hand in the database (owner decision 2026-12-02) | Not planned |
| Hardening | Load test of the shift-change peak (shared time readings), which also tunes the apps' sizes and scale rules; security review and penetration test, outage drills, alerts, restore drill, runbooks | 8 |
| Supply chain | Dependency, licence and container scanning and an OWASP ZAP baseline in CI. gitleaks and Dependabot already run; CodeQL needs paid GitHub Advanced Security on a private repository | 8 (proposed; the specification sets no phase) |
| Hosting | Staging; deployments from GitHub Actions instead of a developer machine; production monitoring and alerts; a custom domain, which leaves passkeys made before it unusable; Azure SQL in Switzerland once the subscription may create servers there. The first deployment is done ([Production](#production)) | 9 |
| Secrets and keys | Protected storage for users' authenticator keys (Key Vault already wraps the data protection key ring in the deployment setup); before that, purge protection on the vault (Aspire leaves it off), because a purged key would then make every second factor unrecoverable, while today it only ends sessions; TLS and a rotated password on the provided Redis (an owner action) | 9 |
| Legal and launch | Signed data processing agreement; pilot and acceptance with the Zurich customer; how breaks of 30 min or more are recorded (D7, open with the owner); time.now's terms for commercial use (open with the owner) | 8, 9 |
| Local walkthrough | One run of the whole system with `aspire run` on the developer machine, the UI included; CI starts the same AppHost for every test | When the machine has memory free |
| Accessibility by a person | A check with the keyboard alone and a screen reader; the automated rules pass on every screen | 8 |

The specification's go-live test cases (section 8):

| Case | Status |
| --- | --- |
| The DST cases for 2026 and 2027 through the API | Spring forward, fall back and the repeated hour pass in CI with scripted provider times, and a provider answer inside the skipped hour is rejected. Manual times in the clock-change hours are refused or need their offset, tested through the API |
| The same idempotency key twice gives one shift; two keys in parallel give one 201 and one 409 | Passes in CI |
| A slow primary provider falls back; both failing gives 503, nothing written, the attempt audited | Passes in CI |
| A provider offset against the IANA rules, or more than 2 min off the server clock, is rejected | Passes; the alert comes in Phase 8 |
| Another company's ids answer 404 on every endpoint; raw SQL under another company returns no rows | Passes in CI |
| Clocking works with Redis stopped, and a job run is skipped meanwhile | Passes in CI |
| A month lock racing a correction: exactly one wins | Dropped: the month lock is a dummy (owner decision 2026-12-02) |
| Export totals equal the sum of instant differences | Dropped: the export is a dummy (owner decision 2026-12-02); the timesheet totals are tested |
| The missing clock-out sweep flags a shift once | Passes in CI |

## Test

```
dotnet test -c Release
```

The web app's tests run with Node 24.22.3:

```
cd web/attendance-web
npm ci
npm test
```

- `tests/Attendance.Domain.Tests`:
  - shift rules and the missing clock-out limit; manual shifts, corrections and voids, with their revisions and the 24-hour limit;
  - DST cases for 2026 and 2027, with manual times in the skipped and repeated hours;
  - month lengths;
  - sign-in names and company codes;
  - team names;
  - ids that sort in SQL Server's order.
- `tests/Attendance.Application.Tests`:
  - `TrustedClock`: validation, failover, provider health, server-clock skew, metrics;
  - the platform, company-settings, employee, team and clocking handlers, with fakes: stored and released answers, refusals before the key is claimed, flagging and timesheet totals, and the Manager role following the team links;
  - the correction handlers, with fakes: who may change which shift, reasons, the clock-change hours of 2026 and 2027, times later than now, overlaps, versions and replays, and the shift history;
  - the manager views and the audit query, with fakes: pages, names and cursors, the checks on limits, ranges and cursors, and reach for employees and teams;
  - the job runner: every outcome, the lock's budget, and the metrics starting at 0;
  - the data export, with fakes: an unknown employee or a failed read writes no audit row, a finished export writes exactly one, actors read as self, a name or the system, what the person did to others keeps only the time and the action, clock events and corrections land on their shifts, and shifts come out in time order.
- `tests/Attendance.Infrastructure.Tests`:
  - the time.now and time.foo adapters against recorded bodies, timeouts, cancellation and the no-retry registration;
  - the SQL Server id order and the company carried by a pooled context;
  - TOTP against the RFC 6238 vectors, activation-code and recovery-code formats, and the password rules;
  - the job's company cursor: a failing company does not stop the rest, and a cut-short run resumes where it stopped.
  - The data export's audit read keeps one SQL shape, with a single JSON parameter, for 3 or 3,000 shifts.
  - The live contract tests run only with `ATTENDANCE_LIVE_TESTS=1`.
- `web/attendance-web` (Vitest): the antiforgery token (shared, sent on writes only, dropped after a 401 and retried once after a refusal), problem messages, the return path after sign-in, the first language and both languages' texts, times in the company's zone, the sign-in page with every second step and the demo accounts' buttons (shown only while the API lists them, and never when signing in again), activation and the password rules, enrolment with the recovery codes, the account page, the sign-in again before a change (someone else's passkey reloads the app), the operator's companies, the clock (a key kept while an answer may have gone through and dropped once the status shows the action took effect, after 10 minutes or when the other action is tapped, a new one after a final answer, one retry when the server was busy, a countdown while the time service is down, a start entered by hand), the timesheet periods (Monday weeks, whole months, today in the company's zone, a broken address falling back), the month calendar (each day's time and marks, the chosen day's shifts below without a new request, one tab stop, arrow keys kept inside the month), each shift's history (an open shift, a void), the admin's employee list, adding a person, edits with a second save after a sign-in changed the version, deactivation, resets and the data export, the CSV import's checks and reports, the teams page with its name and manager dialogs, the settings form (only changed fields, ranges, a 412), the audit log (names and labels, the action and person filters, links that lead back, details, paging), the payroll samples (lock, reopen with a reason, both downloads, month navigation), the offset in the hour that repeats, the reads worth retrying, the app's pages and the navigation, and a failed sign-out.
- `tests/Attendance.Api.Tests`: the OpenAPI document against `docs/openapi/v1.json`, in process; the web app's hosting: a fresh nonce on every page, no spelling of the page's path without its policy, assets cached for a year and missing ones answered before authentication, the paths kept for the API, and a missing build; the production cookie settings, the MFA and passkey rules (the 10-minute rule for sensitive changes included), problem codes, the JSON context and the Idempotency-Key header; the demo accounts' list, given only while the demo is on; the payroll samples: month values, the sample table, the CSV file and the XLSX workbook, checked by the Open XML validator; the data export's file name, and a walk over its types that finds no secret field.
- `tests/Attendance.Gateway.Tests`: the gateway on a real Kestrel against a stub API: the per-address allowance, requests in flight, body size, the time limits (the import route's included), its own health, the client address it forwards, the security headers, and reading assets outside the token bucket but not outside the requests in flight; plus the address grouping and the trusted forwarded headers shared with the API.
- `tests/Attendance.Architecture.Tests`: the layer rules (Domain, then Application, then Infrastructure; no layer depends on a host), and that the README shows the AppHost's `Program.cs` exactly as it is.
- `tests/Attendance.EndToEnd.Tests` needs Docker. It starts the whole AppHost once through Aspire.Hosting.Testing, with real SQL Server and Redis containers, and checks:
  - company isolation: the query filter and row-level security;
  - pooled and killed connections, insert-only evidence, shift constraints, DST round trips and the idempotency store;
  - activation, sign-in, lockout, authenticator and recovery codes, sessions and sign-out, antiforgery, roles, operator actions and company settings, through a browser-like client;
  - passkeys, through a software authenticator: P-256, `none` attestation, CBOR;
  - adding, listing, editing, deactivating and reactivating employees;
  - the CSV import: added rows with codes, a repeated import changing nothing, a file rejected whole for unknown teams, bad rows or an admin's name, the content type, UTF-8 and size limits, and 500 rows in under 30 seconds;
  - the demo accounts: the README's values sign in with the password alone, a manager a visitor makes in Demo AG still needs a second step, the migrations job repairs what visitors break (second steps they add included), a second run changes nothing, and switching off refuses all four;
  - password and authenticator resets: sessions, the old password, a lockout, a half-done two-step sign-in, passkeys, re-enrolment, and resets or factor changes from a session with an old security stamp;
  - teams and managers: a new manager having to enrol a second factor, a manager of two teams keeping the role, and a stray role removed at the next change;
  - another company's ids answering 404 for every id in the contract;
  - the AppHost model: the web dev server's folder and port, and the switch that leaves it out; the API and migrations reading the same demo switch;
  - the web app in Chromium: the page loads under its policy with no violation, deep links, paths outside the app and the page template never served without its policy, the first language and the switch, the manifest and icons, sign-in, one click on a demo account, a wrong password and sign-out, with screenshots in German and English on a phone and a desktop;
  - the operator's way in Chromium (FR-01): the operator signs in with the authenticator, creates a company and invites its admin; the admin activates, sets up an authenticator app, keeps the recovery codes and signs in with one; suspend and resume refuse and allow sign-in;
  - the clock in Chromium on New York time, showing Zurich times (FR-05 to FR-12, FR-21): a double tap records one shift; a clock request carries no body; a clock-out whose answer is lost is retried with the same key and records once; with both time services down nothing is recorded and the refusal is audited, then the same tap succeeds; a clock-out past the limit is refused and the shift shows as missing its clock-out; day, week and month totals agree;
  - passkeys in Chromium's virtual authenticator: a passkey as the second step, and removing a passkey after signing in again with it;
  - the admin's screens in Chromium (FR-02 to FR-04, FR-16 to FR-20, FR-22): adding, deactivating and resetting employees, the import, the data export; teams with a taken name, a rename and two managers; the settings with the retention statement; the audit log naming who clocked in, corrected, exported and signed in, its filters and the way to the shift and back; the payroll samples with both downloads;
  - accessibility: axe-core's WCAG A and AA rules on every screenshot, in both languages on a phone and a desktop;
  - the session's description of the person: company, zone, sign-in time and second-factor state;
  - corrections: the 2026 clock-change hours and the refusals of both years, a double submit, versions, overlaps, a manager's reach, and the employee's history and timesheet after a correction and a void;
  - manager views: a team's shifts with marks and pages, two shifts sharing a start, filters outside reach, and who is clocked in now;
  - the worker jobs: the sweep flags an overdue shift once and never early, and an inactive employee's open shift; a run is skipped while another holds the lock or Redis is stopped; the lock's expiry and release; the cleanup works in batches; the worker login's exact rights and the flag procedure's rule;
  - the audit log: pages newest first, events sharing a time paged by id, the actor and action filters, another company's events kept out, and admins only;
  - the payroll samples: every month stays open whatever a lock answers, reopen reasons, both export files, admins only, and no audit rows;
  - the data export: the contents, the headers and one audit row, no stored secret anywhere in the file, a manager's action on a colleague cut to the time and the action, a deactivated employee, admins only, and 2,500 shifts in one answer;
  - clocking against fake time providers: client times ignored, retries and parallel keys, a slow or wrong provider, both providers down, the 2026 and 2027 clock changes, status and timesheets, the missing clock-out limit, the per-user limit, and clocking with Redis stopped.

## Documentation

| File | Holds |
| --- | --- |
| [`DECISIONS.md`](DECISIONS.md) | Decisions with the alternatives weighed, edge cases and their handling, deliberate exclusions, known limitations |
| [`docs/claude-code.md`](docs/claude-code.md) | How Claude Code was used, the evidence per pull request, and where its output needed review or a person |
| [`CLAUDE.md`](CLAUDE.md) | The rules Claude Code follows in this repository |
| [`.claude/`](.claude/) | The approved work plans, the independent reviewer's brief, and a snapshot of the project memory |
| [`docs/g2-report.md`](docs/g2-report.md) | Gate G2: every functional requirement mapped to the browser tests that pass it |
| [`docs/threat-model.md`](docs/threat-model.md) | STRIDE threat model |
| [`docs/openapi/v1.json`](docs/openapi/v1.json) | The published API contract |

## Status

**Complete as a tested demo** (owner decision 2026-12-03). Phases 0 to 7 are merged. Phase 5 meets its gate in CI, and Phase 7 meets G2: every functional requirement passes in the browser ([G2 report](docs/g2-report.md)). Phase 6 was trimmed to the core (owner decisions 2026-12-02): the payroll endpoints answer with samples, and admins export one person's data as a JSON file; there is no retention purge and no contract-end export or deletion. Phase 9 began with the first deployment on 2026-12-05: the demo runs in Azure Switzerland North, with its database in Italy North ([Production](#production)). Phase 8 (hardening) and the rest of Phase 9 are [next steps](#next-steps). The phases and their gates are in section 7 of the specification.

| Phase | Delivered | Pull requests |
| --- | --- | --- |
| 0 Foundation | Repository, CI, Aspire AppHost, threat model | [#1](https://github.com/MrZakos/attendance/pull/1) |
| 1 Domain and trusted time | Shift and employee rules, DST, the time.now and time.foo clients behind `TrustedClock` | [#2](https://github.com/MrZakos/attendance/pull/2) |
| 2 Persistence and isolation | EF Core 11, row-level security, the API login, the migrations job, the idempotency store | [#3](https://github.com/MrZakos/attendance/pull/3) |
| 3 Identity and access | Accounts, sessions, MFA, recovery codes and passkeys, operator flows | [#4](https://github.com/MrZakos/attendance/pull/4), [#5](https://github.com/MrZakos/attendance/pull/5) |
| 4 Clocking API | Adding employees, clock-in and clock-out, status and timesheets | [#6](https://github.com/MrZakos/attendance/pull/6), [#7](https://github.com/MrZakos/attendance/pull/7) |
| 5 Management | Gateway and metrics; employees, teams, managers, resets and the CSV import; demo accounts; corrections and manager views; the audit log; the worker's jobs | [#8](https://github.com/MrZakos/attendance/pull/8) to [#21](https://github.com/MrZakos/attendance/pull/21) |
| 6 Payroll samples and data export | Payroll endpoints that answer with samples; one person's data as a JSON file | [#24](https://github.com/MrZakos/attendance/pull/24), [#25](https://github.com/MrZakos/attendance/pull/25) |
| 7 Web app | 7a: the app served by the API under a strict CSP, the client generated from the contract, password sign-in, the overview and About in German and English. 7b: every second step, activation, enrolment, the account page, signing in again before sensitive changes, and the operator's companies. 7c-1: the employee's clock, timesheet and shift history. 7c-2: the manager's presence and team shifts, and adding, correcting and voiding shifts. 7d-1: the admin's employees, resets, data export and CSV import. 7d-2 and 7d-3: the admin's teams, settings, audit log and payroll; the accessibility sweep; the G2 report and the closing documents | [#26](https://github.com/MrZakos/attendance/pull/26), [#27](https://github.com/MrZakos/attendance/pull/27), [#32](https://github.com/MrZakos/attendance/pull/32), [#35](https://github.com/MrZakos/attendance/pull/35), [#36](https://github.com/MrZakos/attendance/pull/36), [#37](https://github.com/MrZakos/attendance/pull/37) |
| 9 Hosting (first deployment) | The published setup made deployable: the database reached with managed identities and no password, forwarded headers behind Container Apps, the passkey domain from the gateway's address, the web build and the migrations run inside `aspire deploy`; Azure SQL in Italy North | [#47](https://github.com/MrZakos/attendance/pull/47) |
