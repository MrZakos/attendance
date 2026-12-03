using Attendance.Application.Companies;
using Attendance.Application.Messaging;

namespace Attendance.Application.Platform.ListCompanies;

public sealed class ListCompaniesHandler(ICompanyDirectory directory) : IQueryHandler<ListCompaniesQuery, IReadOnlyList<CompanyListing>>
{
    public Task<IReadOnlyList<CompanyListing>> HandleAsync(ListCompaniesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        return directory.ListAsync(cancellationToken);
    }
}
