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

    public static async Task<bool> FlagMissingClockOutAsync(
        DbContext context,
        TenantId company,
        ShiftId shift,
        int revision,
        Guid audit,
        string data,
        CancellationToken cancellationToken)
    {
        await using var command = await CommandAsync(context, SecurityMigrations.FlagMissingClockOut, cancellationToken);
        Add(command, "@Company", company.Value);
        Add(command, "@Shift", shift.Value);
        Add(command, "@Revision", revision);
        Add(command, "@Audit", audit);
        Add(command, "@Data", data);
        var flagged = command.CreateParameter();
        flagged.Direction = ParameterDirection.ReturnValue;
        command.Parameters.Add(flagged);
        await command.ExecuteNonQueryAsync(cancellationToken);
        return flagged.Value is 1;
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
