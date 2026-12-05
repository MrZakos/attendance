using System.Text.RegularExpressions;
using Attendance.Infrastructure.Accounts;
using Attendance.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;

namespace Attendance.Infrastructure.Tests;

public sealed partial class MigrationDataStatementsTests
{
    private const int MatchTimeoutMilliseconds = 1000;
    private static readonly string[] MigrationsProvenPerCompany = [];

    [Fact]
    public void NoMigrationChangesCompanyRows()
    {
        using var attendance = new DesignTimeDbContextFactory().CreateDbContext([]);
        using var accounts = new AccountsDesignTimeDbContextFactory().CreateDbContext([]);
        var companyTables = CompanyTables(attendance);

        var operations = OperationsOf(attendance).Concat(OperationsOf(accounts)).ToList();
        operations.ShouldContain(change => change.Operation is SqlOperation && ((SqlOperation)change.Operation).Sql.Contains("SECURITY POLICY", StringComparison.Ordinal));
        operations.ShouldContain(change => change.Operation is InsertDataOperation);

        var changes = operations
            .Where(change => !MigrationsProvenPerCompany.Contains(change.Migration, StringComparer.Ordinal))
            .SelectMany(change => CompanyTablesChangedBy(change.Operation, companyTables).Select(table => $"{change.Migration}: {table}"))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        changes.ShouldBeEmpty(
            "In Azure the migrator is a db_owner member that row-level security filters, so a migration that changes company rows changes none there. "
            + "Write it per company (CLAUDE.md, Database), prove it on rows of two companies, then list it in MigrationsProvenPerCompany.");
    }

    [Theory]
    [InlineData("UPDATE [dbo].[Shifts] SET [Status] = 1;")]
    [InlineData("UPDATE [s] SET [Status] = 1 FROM [dbo].[Shifts] AS [s];")]
    [InlineData("INSERT INTO [dbo].[Teams] ([Id]) VALUES (1);")]
    [InlineData("DELETE TOP (500) FROM dbo.IdempotencyKeys WHERE 1 = 1;")]
    [InlineData("MERGE [dbo].[Employees] AS [e] USING (SELECT 1 AS [x]) AS [s] ON 1 = 0 WHEN NOT MATCHED THEN INSERT ([Id]) VALUES (1);")]
    [InlineData("TRUNCATE TABLE [dbo].[AuditEvents];")]
    public void DataStatementsOnCompanyTablesAreFound(string sql)
    {
        using var attendance = new DesignTimeDbContextFactory().CreateDbContext([]);

        CompanyTablesChangedBy(new SqlOperation { Sql = sql }, CompanyTables(attendance)).ShouldNotBeEmpty();
    }

    [Theory]
    [InlineData("GRANT SELECT, INSERT, UPDATE, DELETE ON [dbo].[Shifts] TO [attendance_app];")]
    [InlineData("DENY UPDATE ON [dbo].[ClockEvents] TO [attendance_app];")]
    [InlineData("ALTER SECURITY POLICY [security].[TenantIsolation] ADD BLOCK PREDICATE [security].[fn_tenant]([TenantId]) ON [dbo].[Shifts] AFTER UPDATE, ADD BLOCK PREDICATE [security].[fn_tenant]([TenantId]) ON [dbo].[Teams] BEFORE DELETE;")]
    [InlineData("CREATE OR ALTER PROCEDURE [security].[FlagMissingClockOut] AS UPDATE [dbo].[Shifts] SET [Status] = 2;")]
    [InlineData("INSERT INTO [dbo].[AspNetRoles] ([Id]) VALUES (1);")]
    public void DefinitionsRightsAndGlobalTablesAreNotDataChangesOnCompanyTables(string sql)
    {
        using var attendance = new DesignTimeDbContextFactory().CreateDbContext([]);

        CompanyTablesChangedBy(new SqlOperation { Sql = sql }, CompanyTables(attendance)).ShouldBeEmpty();
    }

    private static HashSet<string> CompanyTables(AttendanceDbContext context)
    {
        var tables = context.Model.GetEntityTypes()
            .Where(entity => entity.FindProperty(TenantTables.TenantIdColumn) is not null)
            .Select(entity => entity.GetTableName())
            .OfType<string>()
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        tables.Add(TenantTables.CompaniesTable);
        return tables;
    }

    private static IEnumerable<(string Migration, MigrationOperation Operation)> OperationsOf(DbContext context)
    {
        var migrations = context.GetService<IMigrationsAssembly>();
        var provider = context.Database.ProviderName!;
        foreach (var (id, type) in migrations.Migrations)
        {
            var migration = migrations.CreateMigration(type, provider);
            foreach (var operation in migration.UpOperations.Concat(migration.DownOperations))
            {
                yield return (id, operation);
            }
        }
    }

    private static IEnumerable<string> CompanyTablesChangedBy(MigrationOperation operation, HashSet<string> companyTables) =>
        operation switch
        {
            InsertDataOperation insert when companyTables.Contains(insert.Table) => [insert.Table],
            UpdateDataOperation update when companyTables.Contains(update.Table) => [update.Table],
            DeleteDataOperation delete when companyTables.Contains(delete.Table) => [delete.Table],
            SqlOperation sql when !DefinesAModule().IsMatch(sql.Sql) && DataStatement().IsMatch(sql.Sql) =>
                companyTables.Where(table => Regex.IsMatch(sql.Sql, $@"(?<![\w$#@])\[?{Regex.Escape(table)}\]?(?![\w$#@])", RegexOptions.IgnoreCase, TimeSpan.FromMilliseconds(MatchTimeoutMilliseconds))),
            _ => [],
        };

    [GeneratedRegex(@"^\s*(?:CREATE|ALTER)\s+(?:OR\s+ALTER\s+)?(?:PROCEDURE|PROC|FUNCTION|VIEW|TRIGGER)\b", RegexOptions.IgnoreCase, MatchTimeoutMilliseconds)]
    private static partial Regex DefinesAModule();

    [GeneratedRegex(
        @"\bUPDATE\s+\S+\s+SET\b|\bINSERT\s+(?:INTO\s+)?(?!ON\b)[\[\w]|(?<!\b(?:AFTER|BEFORE)\s+)\bDELETE\s+(?:TOP\s*\([^)]*\)\s*)?(?:FROM\s+)?(?!ON\b)[\[\w]|\bMERGE\s+|\bTRUNCATE\s+TABLE\b",
        RegexOptions.IgnoreCase,
        MatchTimeoutMilliseconds)]
    private static partial Regex DataStatement();
}
