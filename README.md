# Attendance

[![CI](https://github.com/MrZakos/attendance/actions/workflows/ci.yml/badge.svg)](https://github.com/MrZakos/attendance/actions/workflows/ci.yml)

**Production URL:** <https://gateway.yellowflower-4c5c8228.switzerlandnorth.azurecontainerapps.io>, the live demo. Sign in with one click as any of the [demo accounts](#demo-accounts).

**A multi-tenant time clock for Swiss companies in which no clock time comes from a device.** Employees clock in and out from a browser; the server takes every clock-in and clock-out time from an external Europe/Zurich time source and stores it with its UTC offset, so a clock change never moves an hour.

- **Who uses it:** employees clock in and out and see their timesheets; managers see who is in and correct their teams' shifts with a reason; company admins run employees, teams, settings, the audit log and payroll samples; a platform operator runs the companies. In German and English, on a phone or a computer.
- **Time:** only from time.now, with time.foo as the fallback, checked against the IANA zone rules and the server clock. When no time passes the checks, the clock action is refused, never guessed.
- **Isolation:** every company's rows are guarded twice, by the EF Core query filter and by SQL Server row-level security.
- **Sign-in:** built-in accounts with a password and an authenticator app or recovery codes as the second step, or a passkey on its own; sessions are kept on the server.
- **Built with:** .NET 11, Aspire 17, Minimal APIs, EF Core 11 on SQL Server, a YARP gateway and Redis for job locks only; the browser app is React 19 with Vite, TypeScript 7 and MUI, served from the same origin.
- **Runs on:** Azure Container Apps in Switzerland North, with Azure SQL in Italy North, deployed with one `aspire deploy` ([Production](#production)).
- **Tested by:** about 1,250 tests on every pull request: 940 .NET tests, 263 of them end to end against real SQL Server and Redis and in Chromium, and 308 web app tests.
- **Status:** complete as a tested demo and live, but not ready for paying customers yet ([Production readiness](#production-readiness)).

## Run locally

You need the .NET SDK 11.0.100, the Aspire CLI 17.0.0 (`dotnet tool install -g Aspire.Cli --version 17.0.0`), Docker with at least 2 GB of memory for SQL Server, and Node 24.22.3 (`web/attendance-web/.nvmrc`).

```
git clone https://github.com/MrZakos/attendance.git
cd attendance
aspire run
```

- The app opens at http://localhost:5173, the gateway answers at http://localhost:5080, and the terminal prints the link to the Aspire dashboard. The first start pulls the container images and takes a few minutes.
- The [demo accounts](#demo-accounts) work at once.
- Tests: `dotnet test -c Release`, and `npm ci` then `npm test` in `web/attendance-web`.
- Stop with Ctrl+C.

Secrets, the real operator account, Grafana, the API page and every test suite: [docs/development.md](docs/development.md).

## Demo accounts

One ready-made account per role, locally and in every deployment while the demo is on (`demo-accounts`, on by default), the live one included. One click on its button on the sign-in page signs in, or the password alone.

| Role | Sign-in name | Password |
| --- | --- | --- |
| Platform operator | `demo@platform` | `Platform-Tour-2026` |
| Company admin of Demo AG | `admin@demo` | `Company-Tour-2026` |
| Manager of "Demo team" | `manager@demo` | `Team-Tour-2026` |
| Employee in "Demo team" | `employee@demo` | `Staff-Tour-2026` |

Visitors share these accounts, and while the demo is on every migrations run puts them back as listed. Anyone can sign in while the demo is on, also as the platform operator, so a demo deployment must hold no customer data ([details](docs/production.md#demo-accounts)).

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
| ![The Aspire dashboard's resources: SQL Server, Redis, the API, gateway, worker, the migrator (a project that has finished), web app, Prometheus and Grafana, and the run's parameter names without their values](docs/screens/aspire-resources.png) | ![A clock-out traced from the gateway through the API's ClockOutCommand to the time service](docs/screens/aspire-trace.png) |
| **Aspire dashboard: the API's response times** | **Grafana: the "Attendance core metrics" dashboard** |
| ![The API's request duration chart with P50, P90 and P99](docs/screens/aspire-metrics.png) | ![Grafana with requests per second, API response times by route, an empty rate-limit refusals panel, clock actions and time sources](docs/screens/grafana.png) |

The deployment's resources in the Azure portal are shown under [Production](#production).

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

Database logins, company isolation, a clock-in step by step, a shift's life and monitoring: [docs/architecture.md](docs/architecture.md).

### The AppHost

[`src/Attendance.AppHost/Program.cs`](src/Attendance.AppHost/Program.cs) starts the whole system with `aspire run`, and with `aspire deploy` it builds and deploys the Azure setup. What it creates, and each app's size and scale rules: [docs/architecture.md](docs/architecture.md#the-apphost).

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

## Production

| Environment | Link |
| --- | --- |
| Production app | <https://gateway.yellowflower-4c5c8228.switzerlandnorth.azurecontainerapps.io> |
| Production API (`/api/v1`) | <https://gateway.yellowflower-4c5c8228.switzerlandnorth.azurecontainerapps.io/api/v1>, through the gateway; the API itself is internal |
| Staging | None yet |

- **Switzerland North:** the Container Apps environment with the public gateway, the internal API (which also serves the web app), the worker and the migrations job; Key Vault; the container registry.
- **Italy North (Milan):** Azure SQL, because Azure refuses SQL servers in Switzerland North for this subscription.
- **Azure East US:** the provided Redis Cloud database, which holds only the worker's job locks.

All 15 resources of the resource group `rg-attendance` in the Azure portal. The five managed identities are the environment's (it pulls the images), one each for the API, the worker and migrations, and the SQL server's Entra admin.

![The rg-attendance resource group in the Azure portal: the container apps api, gateway and worker, the container app job migrations, the Container Apps environment, the container registry, the key vault, the Log Analytics workspace, five managed identities, and the SQL server in Italy North with its attendance database](docs/screens/azure-resources.png)

How to deploy, what each run does, and the rate limits: [docs/production.md](docs/production.md).

## Production readiness

The system is complete as a tested demo and runs in Azure, but it is **not ready for paying customers yet**. The full lists, with the go-live test cases, are in [docs/status.md](docs/status.md#production-readiness).

**Already in the code, and tested:**

- **Company isolation:** the EF Core query filter plus SQL Server row-level security, least-privilege database logins for the API and the worker, and a test that tries every id in the API contract against another company.
- **Accounts:** MFA with an authenticator app, recovery codes or passkeys, lockout, one-time activation codes, and sessions on the server that end at once on sign-out or a reset.
- **Trusted time:** clock times only from the external time sources, checked against the zone rules and the server clock; idempotent clock actions; clock changes handled.
- **Front door:** one public gateway with rate limits per client address and limits on request size and time; a Content Security Policy with nonces, HSTS and `nosniff`.
- **Secrets:** Key Vault read with each app's own managed identity, no database passwords in Azure, and the data protection keys wrapped by a vault key.
- **Records:** an append-only audit log, one person's data export, and missing clock-outs flagged, never closed with an invented time.
- **Quality:** about 1,250 tests on every pull request, 263 of them end to end against real SQL Server and Redis and in Chromium, with every captured screen checked against WCAG 2.2 AA, a secret scan and a check of the published Azure setup.

**Still missing:**

| Area | What is missing |
| --- | --- |
| Demo off | A fresh database with `demo-accounts=false`: while the demo runs, anyone can sign in, also as a platform operator |
| Payroll | A real month lock and payroll export; today the endpoints answer with samples (not planned, owner decision 2026-12-02) |
| Data lifecycle | A retention purge, and exporting or deleting a company's data when a customer leaves (not planned, owner decision 2026-12-02) |
| Hardening (Phase 8) | A load test of the shift-change peak, a security review and penetration test, outage and restore drills, alerts, runbooks, a keyboard and screen-reader check |
| Supply chain (proposed) | Dependency, licence and container scanning, an OWASP ZAP baseline and CodeQL in CI; gitleaks and Dependabot already run |
| Hosting (Phase 9) | Staging, deployment from GitHub Actions, monitoring and alerts beyond the container logs and Aspire's dashboard that the environment already has, a custom domain, Azure SQL in Switzerland, and a database that does not pause: the free offer pauses for the rest of the month once its allowance runs out |
| Secrets | Authenticator keys stored protected, purge protection on the vault, TLS and a rotated password on Redis |
| Legal and launch | A signed data processing agreement, a pilot with the Zurich customer, the rule for recording breaks (D7), and time.now's terms for commercial use |

## Documentation

| File | Holds |
| --- | --- |
| [`docs/architecture.md`](docs/architecture.md) | Database logins, the AppHost with sizes and scale rules, company isolation, a clock-in, a shift's life, monitoring, the folder structure |
| [`docs/api.md`](docs/api.md) | Every endpoint and the rules worth knowing before the first call |
| [`docs/development.md`](docs/development.md) | Running locally in detail, the tests and what each suite checks, CI |
| [`docs/production.md`](docs/production.md) | Where it runs, deploying with `aspire deploy`, the demo accounts in detail, rate limits |
| [`docs/status.md`](docs/status.md) | Phases and pull requests, what is built and tested, next steps, the go-live test cases |
| [`DECISIONS.md`](DECISIONS.md) | Decisions with the alternatives weighed, edge cases, deliberate exclusions, known limitations |
| [`docs/threat-model.md`](docs/threat-model.md) | STRIDE threat model |
| [`docs/g2-report.md`](docs/g2-report.md) | Gate G2: every functional requirement mapped to the browser tests that pass it |
| [`docs/openapi/v1.json`](docs/openapi/v1.json) | The published API contract |
| [`docs/claude-code.md`](docs/claude-code.md) | How Claude Code built it, the evidence per pull request, and where its output needed review or a person |
| [`CLAUDE.md`](CLAUDE.md) and [`.claude/`](.claude/) | The rules Claude Code follows here, the approved plans, the reviewer's brief and a snapshot of the project memory |
| [Specification and implementation plan](https://claude.ai/artifact/2Bn8VRswC8dcU11gqaxbWB) and [one-page summary](https://claude.ai/artifact/CeLc34fqBNeBV499VAE8mo) | The source of truth and its summary, on claude.ai; they open only for people the owner shares them with |
