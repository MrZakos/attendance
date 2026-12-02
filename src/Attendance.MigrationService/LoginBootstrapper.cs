using Attendance.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Attendance.MigrationService;

internal sealed partial class LoginBootstrapper(
    TenantDbContextFactory contexts,
    IOptionsMonitor<DatabaseLoginOptions> logins,
    ILogger<LoginBootstrapper> logger)
{
    private readonly ILogger<LoginBootstrapper> _logger = logger;

    public async Task EnsureAsync(string login, string role, CancellationToken cancellationToken)
    {
        var options = logins.Get(login);
        if (string.IsNullOrEmpty(options.Password) || string.IsNullOrWhiteSpace(options.Name))
        {
            LogManagedElsewhere(login);
            return;
        }

        await using var context = contexts.CreateFor(default);
        await context.Database.ExecuteSqlAsync($"""
            DECLARE @login sysname = {options.Name};
            DECLARE @role sysname = {role};
            DECLARE @quotedLogin nvarchar(258) = QUOTENAME(@login);
            DECLARE @quotedPassword nvarchar(max) = N'N''' + REPLACE({options.Password}, N'''', N'''''') + N'''';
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

        LogEnsured(options.Name, role);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Login {Login} is ready as a member of {Role}")]
    private partial void LogEnsured(string login, string role);

    [LoggerMessage(Level = LogLevel.Information, Message = "No password is configured for {Login}; that identity is managed outside the migrator")]
    private partial void LogManagedElsewhere(string login);
}
