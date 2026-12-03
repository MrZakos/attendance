using Attendance.Application.Companies;
using Attendance.Domain.Identity;
using Attendance.Domain.Tenants;
using Attendance.Infrastructure.Persistence;

namespace Attendance.Infrastructure.Companies;

internal sealed class CompanyDirectory(TenantDbContextFactory contexts) : ICompanyDirectory
{
    public async Task<IReadOnlyList<CompanyListing>> ListAsync(CancellationToken cancellationToken)
    {
        await using var context = contexts.CreateFor(default);
        await using var command = await StoredProcedures.CommandAsync(context, SecurityMigrations.CompanyDirectory, cancellationToken);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var companies = new List<CompanyListing>();
        while (await reader.ReadAsync(cancellationToken))
        {
            companies.Add(new CompanyListing(
                new TenantId(reader.GetGuid(0)),
                reader.GetString(1),
                reader.GetString(2),
                (TenantStatus)reader.GetByte(3),
                reader.GetString(4)));
        }

        return companies;
    }
}
