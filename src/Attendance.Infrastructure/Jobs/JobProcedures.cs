using System.Data;
using Attendance.Domain.Identity;
using Attendance.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Attendance.Infrastructure.Jobs;

internal static class JobProcedures
{
    public static async Task<IReadOnlyList<TenantId>> CompaniesAsync(TenantDbContextFactory contexts, CancellationToken cancellationToken)
    {
        await using var context = contexts.CreateFor(default);
        await using var command = await StoredProcedures.CommandAsync(context, SecurityMigrations.CompaniesForJobs, cancellationToken);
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
        await using var command = await StoredProcedures.CommandAsync(context, SecurityMigrations.FlagMissingClockOut, cancellationToken);
        StoredProcedures.Add(command, "@Company", company.Value);
        StoredProcedures.Add(command, "@Shift", shift.Value);
        StoredProcedures.Add(command, "@Audit", audit);
        var reason = command.CreateParameter();
        reason.ParameterName = "@Reason";
        reason.DbType = DbType.AnsiString;
        reason.Size = 20;
        reason.Direction = ParameterDirection.Output;
        command.Parameters.Add(reason);
        await command.ExecuteNonQueryAsync(cancellationToken);
        return reason.Value as string;
    }
}
