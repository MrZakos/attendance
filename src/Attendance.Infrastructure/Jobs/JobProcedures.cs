using System.Data;
using System.Data.Common;
using Attendance.Domain.Identity;
using Attendance.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Attendance.Infrastructure.Jobs;

internal static class JobProcedures
{
    public static async Task<IReadOnlyList<TenantId>> CompaniesAsync(TenantDbContextFactory contexts, CancellationToken cancellationToken)
    {
        await using var context = contexts.CreateFor(default);
        await using var command = await CommandAsync(context, SecurityMigrations.CompaniesForJobs, cancellationToken);
        var companies = new List<TenantId>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            companies.Add(new TenantId(reader.GetGuid(0)));
        }

        return companies;
    }

    public static async Task<string?> FlagMissingClockOutAsync(DbContext context, TenantId company, ShiftId shift, Guid audit, CancellationToken cancellationToken)
    {
        await using var command = await CommandAsync(context, SecurityMigrations.FlagMissingClockOut, cancellationToken);
        Add(command, "@Company", company.Value);
        Add(command, "@Shift", shift.Value);
        Add(command, "@Audit", audit);
        var reason = command.CreateParameter();
        reason.ParameterName = "@Reason";
        reason.DbType = DbType.AnsiString;
        reason.Size = 20;
        reason.Direction = ParameterDirection.Output;
        command.Parameters.Add(reason);
        await command.ExecuteNonQueryAsync(cancellationToken);
        return reason.Value as string;
    }

    private static async Task<DbCommand> CommandAsync(DbContext context, string procedure, CancellationToken cancellationToken)
    {
        await context.Database.OpenConnectionAsync(cancellationToken);
        var command = context.Database.GetDbConnection().CreateCommand();
        command.CommandText = procedure;
        command.CommandType = CommandType.StoredProcedure;
        return command;
    }

    private static void Add(DbCommand command, string name, object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }
}
