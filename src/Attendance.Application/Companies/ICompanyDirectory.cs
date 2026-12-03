namespace Attendance.Application.Companies;

public interface ICompanyDirectory
{
    Task<IReadOnlyList<CompanyListing>> ListAsync(CancellationToken cancellationToken);
}
