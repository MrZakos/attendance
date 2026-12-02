using System.Data;
using Attendance.Domain.Identity;
using Attendance.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Attendance.Infrastructure.Jobs;

internal static class JobCompanies
{
    public static async Task<IReadOnlyList<TenantId>> ListAsync(TenantDbContextFactory contexts, CancellationToken cancellationToken)
    {
        await using var context = contexts.CreateFor(default);
        await context.Database.OpenConnectionAsync(cancellationToken);
        await using var command = context.Database.GetDbConnection().CreateCommand();
        command.CommandText = SecurityMigrations.CompaniesForJobs;
        command.CommandType = CommandType.StoredProcedure;
        var companies = new List<TenantId>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            companies.Add(new TenantId(reader.GetGuid(0)));
        }

        return companies;
    }
}
