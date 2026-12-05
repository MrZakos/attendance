using System.Text.RegularExpressions;
using Attendance.Infrastructure.Accounts;
using Attendance.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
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

        var commands = CommandsOf(attendance).Concat(CommandsOf(accounts)).ToList();
        commands.ShouldContain(command => command.Sql.Contains("SECURITY POLICY", StringComparison.Ordinal));
        commands.ShouldContain(command => command.Sql.Contains("INSERT INTO", StringComparison.Ordinal));

        var changes = commands
            .Where(command => !MigrationsProvenPerCompany.Contains(command.Migration, StringComparer.Ordinal))
            .SelectMany(command => CompanyTablesChangedBy(command.Sql, companyTables).Select(table => $"{command.Migration}: {table}"))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        changes.ShouldBeEmpty(
            "In Azure the migrator is a db_owner member that row-level security filters, so a migration that changes company rows changes none there. "
            + "Write it per company (CLAUDE.md, Database), prove it on rows of two companies, then list it in MigrationsProvenPerCompany.");
    }

    [Fact]
    public void TheBackfillEfWritesBeforeANotNullColumnIsFound()
    {
        using var attendance = new DesignTimeDbContextFactory().CreateDbContext([]);
        var operation = new AlterColumnOperation
        {
            Table = "Shifts",
            Name = "Revision",
            ClrType = typeof(int),
            IsNullable = false,
            DefaultValue = 0,
            OldColumn = new AddColumnOperation { Table = "Shifts", Name = "Revision", ClrType = typeof(int), IsNullable = true },
        };

        var commands = attendance.GetService<IMigrationsSqlGenerator>().Generate([operation], attendance.GetService<IDesignTimeModel>().Model);

        commands.SelectMany(command => CompanyTablesChangedBy(command.CommandText, CompanyTables(attendance))).ShouldContain(table => string.Equals(table, "Shifts", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("UPDATE [dbo].[Shifts] SET [Status] = 1;")]
    [InlineData("UPDATE [Shifts] SET [Revision] = 0 WHERE [Revision] IS NULL;")]
    [InlineData("UPDATE [s] SET [Status] = 1 FROM [dbo].[Shifts] AS [s];")]
    [InlineData("UPDATE TOP (1000) [dbo].[Shifts] SET [Revision] = 1 WHERE [Revision] IS NULL;")]
    [InlineData("WHILE 1 = 1 BEGIN UPDATE TOP (500) [dbo].[Shifts] SET [Revision] = 1 WHERE [Revision] IS NULL; IF @@ROWCOUNT = 0 BREAK; END")]
    [InlineData("UPDATE TOP (10) PERCENT [dbo].[Shifts] SET [Revision] = 1;")]
    [InlineData("UPDATE [dbo].[Shifts] WITH (TABLOCK) SET [Revision] = 1;")]
    [InlineData("UPDATE [dbo].[Shifts] WITH (TABLOCK, INDEX(IX_Shifts_Status)) SET [Revision] = 1;")]
    [InlineData("SET XACT_ABORT ON\nUPDATE [dbo].[Shifts] SET [Revision] = 1;")]
    [InlineData("SET NOCOUNT ON\nUPDATE TOP (500) [dbo].[Shifts] SET [Revision] = 0 WHERE [Revision] IS NULL;")]
    [InlineData("SET NOCOUNT ON\nDELETE FROM [dbo].[IdempotencyKeys] WHERE 1 = 1;")]
    [InlineData("INSERT INTO [dbo].[Teams] ([Id]) VALUES (1);")]
    [InlineData("INSERT TOP (5) INTO [dbo].[Teams] ([Id]) SELECT 1;")]
    [InlineData("DELETE TOP (500) FROM dbo.IdempotencyKeys WHERE 1 = 1;")]
    [InlineData("MERGE [dbo].[Employees] AS [e] USING (SELECT 1 AS [x]) AS [s] ON 1 = 0 WHEN NOT MATCHED THEN INSERT ([Id]) VALUES (1);")]
    [InlineData("TRUNCATE TABLE [dbo].[AuditEvents];")]
    public void DataStatementsOnCompanyTablesAreFound(string sql)
    {
        using var attendance = new DesignTimeDbContextFactory().CreateDbContext([]);

        CompanyTablesChangedBy(sql, CompanyTables(attendance)).ShouldNotBeEmpty();
    }

    [Theory]
    [InlineData(ReferentialAction.Cascade)]
    [InlineData(ReferentialAction.Restrict)]
    [InlineData(ReferentialAction.SetNull)]
    [InlineData(ReferentialAction.SetDefault)]
    public void AForeignKeyRuleIsNotADataChange(ReferentialAction action)
    {
        using var attendance = new DesignTimeDbContextFactory().CreateDbContext([]);
        var operation = new AddForeignKeyOperation
        {
            Name = "FK_ShiftCorrections_Shifts_Probe",
            Table = "ShiftCorrections",
            Columns = ["TenantId", "ShiftId"],
            PrincipalTable = "Shifts",
            PrincipalColumns = ["TenantId", "Id"],
            OnDelete = action,
            OnUpdate = action,
        };

        var commands = attendance.GetService<IMigrationsSqlGenerator>().Generate([operation], attendance.GetService<IDesignTimeModel>().Model);

        commands.ShouldContain(command => command.CommandText.Contains("ON DELETE", StringComparison.Ordinal));
        commands.SelectMany(command => CompanyTablesChangedBy(command.CommandText, CompanyTables(attendance))).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("GRANT SELECT, INSERT, UPDATE, DELETE ON [dbo].[Shifts] TO [attendance_app];")]
    [InlineData("DENY UPDATE ON [dbo].[ClockEvents] TO [attendance_app];")]
    [InlineData("ALTER SECURITY POLICY [security].[TenantIsolation] ADD BLOCK PREDICATE [security].[fn_tenant]([TenantId]) ON [dbo].[Shifts] AFTER UPDATE, ADD BLOCK PREDICATE [security].[fn_tenant]([TenantId]) ON [dbo].[Teams] BEFORE DELETE;")]
    [InlineData("ALTER SECURITY POLICY [security].[TenantIsolation] ADD BLOCK PREDICATE [security].[fn_tenant]([TenantId]) ON [dbo].[Shifts] AFTER INSERT ADD BLOCK PREDICATE [security].[fn_tenant]([TenantId]) ON [dbo].[Shifts] BEFORE UPDATE ADD FILTER PREDICATE [security].[fn_tenant]([TenantId]) ON [dbo].[Teams];")]
    [InlineData("CREATE OR ALTER PROCEDURE [security].[FlagMissingClockOut] AS UPDATE [dbo].[Shifts] SET [Status] = 2;")]
    [InlineData("INSERT INTO [dbo].[AspNetRoles] ([Id]) VALUES (1);")]
    public void DefinitionsRightsAndGlobalTablesAreNotDataChangesOnCompanyTables(string sql)
    {
        using var attendance = new DesignTimeDbContextFactory().CreateDbContext([]);

        CompanyTablesChangedBy(sql, CompanyTables(attendance)).ShouldBeEmpty();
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

    private static IEnumerable<(string Migration, string Sql)> CommandsOf(DbContext context)
    {
        var migrations = context.GetService<IMigrationsAssembly>();
        var generator = context.GetService<IMigrationsSqlGenerator>();
        var initializer = context.GetService<IModelRuntimeInitializer>();
        var provider = context.Database.ProviderName!;
        IModel? Finalized(IModel? model) => model is null ? null : initializer.Initialize(model);

        IModel? previousModel = null;
        foreach (var (id, type) in migrations.Migrations)
        {
            var migration = migrations.CreateMigration(type, provider);
            var targetModel = Finalized(migration.TargetModel);
            var up = generator.Generate(migration.UpOperations, targetModel);
            var down = generator.Generate(migration.DownOperations, previousModel);
            foreach (var command in up.Concat(down))
            {
                yield return (id, command.CommandText);
            }

            previousModel = targetModel;
        }
    }

    private static IEnumerable<string> CompanyTablesChangedBy(string sql, HashSet<string> companyTables) =>
        !DefinesAModule().IsMatch(sql) && DataStatement().IsMatch(sql)
            ? companyTables.Where(table => Regex.IsMatch(sql, $@"(?<![\w$#@])\[?{Regex.Escape(table)}\]?(?![\w$#@])", RegexOptions.IgnoreCase, TimeSpan.FromMilliseconds(MatchTimeoutMilliseconds)))
            : [];

    [GeneratedRegex(@"^\s*(?:CREATE|ALTER)\s+(?:OR\s+ALTER\s+)?(?:PROCEDURE|PROC|FUNCTION|VIEW|TRIGGER)\b", RegexOptions.IgnoreCase, MatchTimeoutMilliseconds)]
    private static partial Regex DefinesAModule();

    [GeneratedRegex(
        @"(?<!\b(?:AFTER|BEFORE)\s+)\bUPDATE\s+(?:TOP\s*\([^)]*\)\s*(?:PERCENT\s+)?)?\S+(?:\s+WITH\s*\((?:[^()]|\([^()]*\))*\))?\s+SET\b"
        + @"|(?<!\b(?:AFTER|BEFORE)\s+)\bINSERT\s+(?:TOP\s*\([^)]*\)\s*(?:PERCENT\s+)?)?(?:INTO\s+)?(?!ON\b)[\[\w]"
        + @"|(?<!\b(?:AFTER|BEFORE)\s+)\bDELETE\s+(?!CASCADE\b|NO\s+ACTION\b|SET\s+(?:NULL|DEFAULT)\b)(?:TOP\s*\([^)]*\)\s*(?:PERCENT\s+)?)?(?:FROM\s+)?(?!ON\b)[\[\w]"
        + @"|\bMERGE\s+|\bTRUNCATE\s+TABLE\b",
        RegexOptions.IgnoreCase,
        MatchTimeoutMilliseconds)]
    private static partial Regex DataStatement();
}
