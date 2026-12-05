using System.Data;
using System.Security.Cryptography;
using Attendance.Infrastructure.Demo;
using Attendance.Infrastructure.Persistence;
using Attendance.MigrationService;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Options;

namespace Attendance.EndToEnd.Tests;

public sealed class MigratorAsOwnerMemberTests(AppHostFixture fixture)
{
    private const string ProbeUser = "entra_probe";
    private const string StaleUser = "entra_stale";
    private const string CurrentUser = "entra_current";
    private const string RehearsalOperator = "rehearsal@platform";
    private static readonly Guid ProbeClientId = Guid.Parse("00112233-4455-6677-8899-aabbccddeeff");

    [Fact]
    public async Task TheMigratorRunsAsAnOwnerMemberThatIsNotDbo()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var suffix = Guid.NewGuid().ToString("N")[..12];
        var database = $"attendance_rehearsal_{suffix}";
        var owner = $"rehearsal_owner_{suffix}";
        var current = $"rehearsal_current_{suffix}";
        var ownerSecret = GeneratedSecret();
        var ownerConnection = new SqlConnectionStringBuilder(fixture.AdminConnectionString) { InitialCatalog = database, UserID = owner, Password = ownerSecret }.ConnectionString;
        var adminConnection = new SqlConnectionStringBuilder(fixture.AdminConnectionString) { InitialCatalog = database }.ConnectionString;

        try
        {
            await ExecuteAsync(fixture.AdminConnectionString, $"CREATE DATABASE [{database}];", cancellationToken);
            await ExecuteAsync(fixture.AdminConnectionString, LoginStatement(owner, ownerSecret), cancellationToken);
            await ExecuteAsync(adminConnection, $"CREATE USER [{owner}] FOR LOGIN [{owner}]; ALTER ROLE [db_owner] ADD MEMBER [{owner}];", cancellationToken);

            var logs = new FakeLogCollector();
            await using var services = MigratorServices(ownerConnection, logs, RehearsalOperator, Environments.Production);
            await using (var scope = services.CreateAsyncScope())
            {
                var migrated = await scope.ServiceProvider.GetRequiredService<DatabaseMigrator>().RunAsync(cancellationToken);
                migrated.ShouldBeTrue(string.Join(Environment.NewLine, logs.GetSnapshot().Where(log => log.Level >= LogLevel.Error).Select(log => $"{log.Message} {log.Exception}")));
            }

            logs.GetSnapshot().ShouldNotContain(log => log.Level >= LogLevel.Error);
            (await QueryAsync(ownerConnection, "SELECT USER_NAME(), IS_ROLEMEMBER(N'db_owner');", cancellationToken)).Single().ShouldBe([owner, 1]);
            (await QueryAsync(adminConnection, "SELECT COUNT(*) FROM [dbo].[Tenants] WHERE [Code] = N'demo';", cancellationToken)).Single().ShouldBe([1]);
            (await QueryAsync(adminConnection, "SELECT COUNT(*) FROM [dbo].[AspNetUsers] WHERE [UserName] IN (N'demo@platform', N'admin@demo', N'manager@demo', N'employee@demo', @operator);", cancellationToken, new SqlParameter("@operator", RehearsalOperator)))
                .Single().ShouldBe([5]);
            (await QueryAsync(adminConnection, "SELECT USER_NAME([principal_id]) FROM sys.schemas WHERE [name] = N'security';", cancellationToken)).Single().ShouldBe(["dbo"]);
            (await CompaniesForJobsAsync(ownerConnection, cancellationToken)).ShouldContain(DemoCredentials.CompanyId.Value);

            await EntraUsersArePlannedAsync(services, adminConnection, current, cancellationToken);
        }
        finally
        {
            SqlConnection.ClearPool(new SqlConnection(ownerConnection));
            SqlConnection.ClearPool(new SqlConnection(adminConnection));
            await ExecuteAsync(
                fixture.AdminConnectionString,
                $"""
                IF DB_ID(N'{database}') IS NOT NULL
                BEGIN
                    ALTER DATABASE [{database}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
                    DROP DATABASE [{database}];
                END
                IF SUSER_ID(N'{owner}') IS NOT NULL DROP LOGIN [{owner}];
                IF SUSER_ID(N'{current}') IS NOT NULL DROP LOGIN [{current}];
                """,
                CancellationToken.None);
        }
    }

    [Fact]
    public async Task TheDefaultOperatorNameIsRefusedOutsideDevelopment()
    {
        var logs = new FakeLogCollector();
        await using (var production = MigratorServices(fixture.AdminConnectionString, logs, " Operator@Platform ", Environments.Production))
        {
            Should.Throw<OptionsValidationException>(() => production.GetRequiredService<IOptions<OperatorOptions>>().Value)
                .Message.ShouldContain(OperatorOptions.DefaultSignInName);
        }

        await using var development = MigratorServices(fixture.AdminConnectionString, logs, OperatorOptions.DefaultSignInName, Environments.Development);
        development.GetRequiredService<IOptions<OperatorOptions>>().Value.SignInName.ShouldBe(OperatorOptions.DefaultSignInName);
    }

    private async Task EntraUsersArePlannedAsync(ServiceProvider services, string adminConnection, string currentLogin, CancellationToken cancellationToken)
    {
        await ExecuteAsync(adminConnection, $"CREATE USER [{StaleUser}] WITHOUT LOGIN;", cancellationToken);
        var currentSid = ProbeClientId.ToByteArray();
        await ExecuteAsync(fixture.AdminConnectionString, LoginStatement(currentLogin, GeneratedSecret(), currentSid), cancellationToken);
        await ExecuteAsync(adminConnection, $"CREATE USER [{CurrentUser}] FOR LOGIN [{currentLogin}]; ALTER ROLE [{DatabasePrincipals.AppRole}] ADD MEMBER [{CurrentUser}];", cancellationToken);
        var sid = $"0x{Convert.ToHexString(currentSid)}";

        await using var scope = services.CreateAsyncScope();
        await using var context = scope.ServiceProvider.GetRequiredService<TenantDbContextFactory>().CreateFor(default);
        (await PlanAsync(context, ProbeUser, cancellationToken))
            .ShouldBe($"CREATE USER [{ProbeUser}] WITH SID = {sid}, TYPE = E; ALTER ROLE [{DatabasePrincipals.AppRole}] ADD MEMBER [{ProbeUser}];");
        (await PlanAsync(context, StaleUser, cancellationToken))
            .ShouldBe($"DROP USER [{StaleUser}]; CREATE USER [{StaleUser}] WITH SID = {sid}, TYPE = E; ALTER ROLE [{DatabasePrincipals.AppRole}] ADD MEMBER [{StaleUser}];");
        (await PlanAsync(context, CurrentUser, cancellationToken)).ShouldBeEmpty();
        await context.Database.ExecuteSqlAsync(EntraDatabaseUsers.Ensure(CurrentUser, ProbeClientId, DatabasePrincipals.AppRole), cancellationToken);
        (await QueryAsync(adminConnection, $"SELECT [type], IS_ROLEMEMBER(N'{DatabasePrincipals.AppRole}', N'{CurrentUser}') FROM sys.database_principals WHERE [name] = N'{CurrentUser}';", cancellationToken))
            .Single().ShouldBe(["S", 1]);
    }

    private static ServiceProvider MigratorServices(string connectionString, FakeLogCollector logs, string operatorSignInName, string environmentName)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                ["ConnectionStrings:attendance"] = connectionString,
                ["Platform:Operator:SignInName"] = operatorSignInName,
                ["Platform:Operator:ActivationCode"] = Convert.ToHexString(RandomNumberGenerator.GetBytes(10)),
                ["Demo:Enabled"] = "true",
            })
            .Build();
        var services = new ServiceCollection()
            .AddSingleton<IConfiguration>(configuration)
            .AddLogging(logging => logging.AddProvider(new FakeLoggerProvider(logs)));
        services.AddDatabaseMigration(configuration, new HostingEnvironment { EnvironmentName = environmentName });
        return services.BuildServiceProvider(validateScopes: true);
    }

    private static async Task<string> PlanAsync(DbContext context, string user, CancellationToken cancellationToken) =>
        (await context.Database.SqlQuery<string>(EntraDatabaseUsers.Plan(user, ProbeClientId, DatabasePrincipals.AppRole)).ToListAsync(cancellationToken)).Single();

    private static string LoginStatement(string login, string secret, byte[]? sid = null) =>
        $"CREATE LOGIN [{login}] WITH PASSWORD = N'{secret}'{(sid is null ? string.Empty : $", SID = 0x{Convert.ToHexString(sid)}")}, CHECK_POLICY = OFF;";

    private static string GeneratedSecret() => $"Rh{Convert.ToHexString(RandomNumberGenerator.GetBytes(16))}9a";

    private static async Task<List<Guid>> CompaniesForJobsAsync(string connectionString, CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "[security].[CompaniesForJobs]";
        command.CommandType = CommandType.StoredProcedure;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var companies = new List<Guid>();
        while (await reader.ReadAsync(cancellationToken))
        {
            companies.Add(reader.GetGuid(0));
        }

        return companies;
    }

    private static async Task ExecuteAsync(string connectionString, string sql, CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task<List<object[]>> QueryAsync(string connectionString, string sql, CancellationToken cancellationToken, params SqlParameter[] parameters)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddRange(parameters);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var rows = new List<object[]>();
        while (await reader.ReadAsync(cancellationToken))
        {
            var values = new object[reader.FieldCount];
            reader.GetValues(values);
            rows.Add(values);
        }

        return rows;
    }
}
