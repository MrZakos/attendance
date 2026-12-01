const string DatabaseName = "attendance";
const string ApiConnectionName = "attendance-api";
const string ApiLoginName = "attendance_api";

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

var migrations = builder.AddDotnetProject("migrations", "../Attendance.MigrationService/Attendance.MigrationService.csproj")
    .WithReference(database)
    .WithEnvironment("Platform__Operator__SignInName", operatorSignInName)
    .WithEnvironment("Platform__Operator__ActivationCode", operatorActivationCode)
    .WaitFor(database);

var passkeyServerDomain = builder.AddParameter("passkey-server-domain", "localhost");

var api = builder.AddDotnetProject("api", "../Attendance.Api/Attendance.Api.csproj")
    .WaitForCompletion(migrations)
    .WithEnvironment("Auth__PasskeyServerDomain", passkeyServerDomain)
    .WithHttpHealthCheck("/health")
    .DisableForwardedHeaders();

builder.AddDotnetProject("gateway", "../Attendance.Gateway/Attendance.Gateway.csproj")
    .WithReference(api)
    .WaitFor(api)
    .WithHttpHealthCheck("/health")
    .WithExternalHttpEndpoints()
    .DisableForwardedHeaders();

if (localSqlServer is { Resource: var sqlServer })
{
    var apiPassword = builder.AddParameter(
        "sql-api-password",
        new GenerateParameterDefault { MinLength = 24, Special = false, MinLower = 1, MinUpper = 1, MinNumeric = 1 },
        secret: true,
        persist: true);

    migrations
        .WithEnvironment("Database__ApiLogin__Name", ApiLoginName)
        .WithEnvironment("Database__ApiLogin__Password", apiPassword);
    var sqlEndpoint = sqlServer.PrimaryEndpoint;
    api.WithEnvironment(
        $"ConnectionStrings__{ApiConnectionName}",
        ReferenceExpression.Create(
            $"Server={sqlEndpoint.Property(EndpointProperty.IPV4Host)},{sqlEndpoint.Property(EndpointProperty.Port)};Database={DatabaseName};User ID={ApiLoginName};Password={apiPassword};TrustServerCertificate=true"));
}
else
{
    api.WithReference(builder.AddConnectionString(ApiConnectionName));
}

builder.AddDotnetProject("worker", "../Attendance.Worker/Attendance.Worker.csproj")
    .WithReference(redis)
    .WaitFor(redis);

await builder.Build().RunAsync();
