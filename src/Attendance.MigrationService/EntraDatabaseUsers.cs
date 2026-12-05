using System.Runtime.CompilerServices;

namespace Attendance.MigrationService;

internal static class EntraDatabaseUsers
{
    private const string Prepare = """
        DECLARE @user sysname = {0};
        DECLARE @role sysname = {2};
        DECLARE @sid varbinary(16) = CONVERT(varbinary(16), CAST({1} AS uniqueidentifier));
        DECLARE @quotedUser nvarchar(258) = QUOTENAME(@user);
        DECLARE @existing varbinary(85) = (SELECT [sid] FROM sys.database_principals WHERE [name] = @user);
        DECLARE @statement nvarchar(max) = N'';
        IF @existing IS NOT NULL AND @existing <> @sid
            SET @statement += N'DROP USER ' + @quotedUser + N'; ';
        IF @existing IS NULL OR @existing <> @sid
            SET @statement += N'CREATE USER ' + @quotedUser + N' WITH SID = ' + CONVERT(nvarchar(max), @sid, 1) + N', TYPE = E; ';
        IF @existing IS NULL OR @existing <> @sid OR ISNULL(IS_ROLEMEMBER(@role, @user), 0) = 0
            SET @statement += N'ALTER ROLE ' + QUOTENAME(@role) + N' ADD MEMBER ' + @quotedUser + N';';

        """;

    private const string Apply = """
        IF @statement <> N''
        BEGIN
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;
            EXEC sys.sp_executesql @statement;
            COMMIT TRANSACTION;
        END
        """;

    private const string Show = "SELECT @statement AS [Value];";

    public static FormattableString Ensure(string user, Guid clientId, string role) =>
        FormattableStringFactory.Create(Prepare + Apply, user, clientId, role);

    public static FormattableString Plan(string user, Guid clientId, string role) =>
        FormattableStringFactory.Create(Prepare + Show, user, clientId, role);
}
