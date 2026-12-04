using System.Globalization;
using Aspire.Hosting.Azure;
using Attendance.AppHost;
using Azure.Provisioning;
using Azure.Provisioning.AppContainers;
using Azure.Provisioning.KeyVault;

const string DatabaseName = "attendance";
const string ApiConnectionName = "attendance-api";
const string ApiLoginName = "attendance_api";
const string WorkerConnectionName = "attendance-worker";
const string WorkerLoginName = "attendance_worker";
const string PrometheusSetting = "Observability__PrometheusOtlpEndpoint";
const string OperatorActivationCodeSetting = "Platform__Operator__ActivationCode";
const string KeyVaultKeyIdSetting = "DataProtection__KeyVaultKeyId";
const int WebDevServerPort = 5173;
const string WebAppDirectory = "../../web/attendance-web";
const int GatewayAndApiMaxReplicas = 3;

var builder = DistributedApplication.CreateBuilder(args);

IResourceBuilder<IResourceWithConnectionString> redis = builder.ExecutionContext.IsPublishMode
    ? builder.AddConnectionString("redis")
    : builder.AddRedis("redis");

IResourceBuilder<SqlServerServerResource>? localSqlServer = null;
var database = builder.AddAzureSqlServer("sql")
    .RunAsContainer(container => localSqlServer = container)
    .AddDatabase(DatabaseName);

var operatorSignInName = builder.AddParameter("operator-sign-in-name", "operator@platform", publishValueAsDefault: true);
var operatorActivationCode = builder.AddParameter(
    "operator-activation-code",
    new GenerateParameterDefault { MinLength = 20, Lower = false, Special = false, MinUpper = 1, MinNumeric = 1 },
    secret: true,
    persist: true);

var demoAccounts = builder.AddParameter("demo-accounts", "true", publishValueAsDefault: true);

var migrations = builder.AddDotnetProject("migrations", "../Attendance.MigrationService/Attendance.MigrationService.csproj")
    .WithReference(database)
    .WithEnvironment("Platform__Operator__SignInName", operatorSignInName)
    .WithEnvironment("Demo__Enabled", demoAccounts)
    .WaitFor(database);

var passkeyServerDomain = builder.AddParameter("passkey-server-domain", "localhost");

var api = builder.AddDotnetProject("api", "../Attendance.Api/Attendance.Api.csproj")
    .WaitForCompletion(migrations)
    .WithEnvironment("Auth__PasskeyServerDomain", passkeyServerDomain)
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
    builder.AddAzureContainerAppEnvironment("aca");
    var vault = builder.AddAzureKeyVault("vault");
    var dataProtectionKey = builder.AddBicepTemplate("data-protection-key", "data-protection-key.bicep")
        .WithParameter("keyVaultName", vault.Resource.NameOutputReference);

    migrations
        .WithEnvironment(OperatorActivationCodeSetting, VaultSecret(vault, operatorActivationCode))
        .WithRoleAssignments(vault, KeyVaultBuiltInRole.KeyVaultSecretsUser)
        .PublishAsAzureContainerAppJob((_, job) =>
        {
            Size(job.Template.Containers, cpu: 0.5, memory: "1Gi");
            job.Configuration.ManualTriggerConfig = new JobConfigurationManualTriggerConfig { Parallelism = 1, ReplicaCompletionCount = 1 };
            job.Configuration.ReplicaRetryLimit = 1;
        });
    api
        .WithEnvironment($"ConnectionStrings__{ApiConnectionName}", VaultConnectionString(vault, builder.AddConnectionString(ApiConnectionName)))
        .WithEnvironment(KeyVaultKeyIdSetting, dataProtectionKey.GetOutput("keyId"))
        .WithRoleAssignments(vault, KeyVaultBuiltInRole.KeyVaultSecretsUser, KeyVaultBuiltInRole.KeyVaultCryptoServiceEncryptionUser)
        .PublishAsAzureContainerApp((_, app) =>
        {
            Size(app.Template.Containers, cpu: 1, memory: "2Gi");
            Scale(app.Template.Scale, GatewayAndApiMaxReplicas, ConcurrentRequestsRule(perCopy: 50), CpuRule(percent: 70));
        });
    gateway.PublishAsAzureContainerApp((_, app) =>
    {
        Size(app.Template.Containers, cpu: 0.5, memory: "1Gi");
        Scale(app.Template.Scale, GatewayAndApiMaxReplicas, ConcurrentRequestsRule(perCopy: 100));
    });
    worker
        .WithEnvironment($"ConnectionStrings__{WorkerConnectionName}", VaultConnectionString(vault, builder.AddConnectionString(WorkerConnectionName)))
        .WithEnvironment($"ConnectionStrings__{redis.Resource.Name}", VaultConnectionString(vault, redis))
        .WithRoleAssignments(vault, KeyVaultBuiltInRole.KeyVaultSecretsUser)
        .PublishAsAzureContainerApp((_, app) =>
        {
            Size(app.Template.Containers, cpu: 0.25, memory: "0.5Gi");
            Scale(app.Template.Scale, maxReplicas: 1);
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
