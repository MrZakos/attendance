using Attendance.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Attendance.MigrationService;

internal sealed partial class ApiLoginBootstrapper(
    TenantDbContextFactory contexts,
    IOptions<ApiLoginOptions> options,
    ILogger<ApiLoginBootstrapper> logger)
{
    private readonly ILogger<ApiLoginBootstrapper> _logger = logger;

    public async Task EnsureAsync(CancellationToken cancellationToken)
    {
        var login = options.Value;
        if (string.IsNullOrEmpty(login.Password) || string.IsNullOrWhiteSpace(login.Name))
        {
            LogManagedElsewhere();
            return;
        }

        await using var context = contexts.CreateFor(default);
        await context.Database.ExecuteSqlAsync($"""
            DECLARE @login sysname = {login.Name};
            DECLARE @role sysname = {DatabasePrincipals.AppRole};
            DECLARE @quotedLogin nvarchar(258) = QUOTENAME(@login);
            DECLARE @quotedPassword nvarchar(max) = N'N''' + REPLACE({login.Password}, N'''', N'''''') + N'''';
            DECLARE @statement nvarchar(max) =
                CASE WHEN SUSER_ID(@login) IS NULL
                    THEN N'CREATE LOGIN ' + @quotedLogin + N' WITH PASSWORD = ' + @quotedPassword + N', CHECK_POLICY = ON, CHECK_EXPIRATION = OFF;'
                    ELSE N'ALTER LOGIN ' + @quotedLogin + N' WITH PASSWORD = ' + @quotedPassword + N';'
                END;
            IF DATABASE_PRINCIPAL_ID(@login) IS NULL
                SET @statement += N' CREATE USER ' + @quotedLogin + N' FOR LOGIN ' + @quotedLogin + N';';
            IF ISNULL(IS_ROLEMEMBER(@role, @login), 0) = 0
                SET @statement += N' ALTER ROLE ' + QUOTENAME(@role) + N' ADD MEMBER ' + @quotedLogin + N';';
            EXEC sys.sp_executesql @statement;
            """, cancellationToken);

        LogEnsured(login.Name, DatabasePrincipals.AppRole);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Login {Login} is ready as a member of {Role}")]
    private partial void LogEnsured(string login, string role);

    [LoggerMessage(Level = LogLevel.Information, Message = "No API login password is configured; the API identity is managed outside the migrator")]
    private partial void LogManagedElsewhere();
}
