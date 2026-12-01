using Attendance.Application.Companies;
using Attendance.Application.Messaging;

namespace Attendance.Application.Company.GetSettings;

public sealed class GetCompanySettingsHandler(ICompanyRegistry companies) : IQueryHandler<GetCompanySettingsQuery, CompanySettingsView?>
{
    public async Task<CompanySettingsView?> HandleAsync(GetCompanySettingsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        return await companies.FindAsync(query.Company, cancellationToken) is { } record ? CompanySettings.View(record) : null;
    }
}
