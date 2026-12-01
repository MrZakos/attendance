using Attendance.Application.Audit;
using Attendance.Application.Companies;
using Attendance.Domain.Identity;
using Attendance.Domain.Tenants;

namespace Attendance.Application.Tests;

internal sealed class FakeCompanyRegistry : ICompanyRegistry
{
    private int _version;

    public Dictionary<TenantId, Tenant> Companies { get; } = [];

    public HashSet<string> TakenCodes { get; } = new(StringComparer.Ordinal);

    public List<(TenantId Company, AuditEntry Entry)> Audit { get; } = [];

    public string CurrentVersion => Version(_version);

    public Task<bool> TryAddAsync(Tenant company, AuditEntry audit, CancellationToken cancellationToken)
    {
        if (!TakenCodes.Add(company.Code))
        {
            return Task.FromResult(false);
        }

        Companies[company.Id] = company;
        Audit.Add((company.Id, audit));
        return Task.FromResult(true);
    }

    public Task<CompanyRecord?> FindAsync(TenantId company, CancellationToken cancellationToken) =>
        Task.FromResult(Companies.TryGetValue(company, out var tenant) ? new CompanyRecord(tenant, CurrentVersion) : null);

    public Task<CompanyChangeResult> ChangeAsync(TenantId company, string? expectedVersion, Func<Tenant, AuditEntry> change, CancellationToken cancellationToken)
    {
        if (!Companies.TryGetValue(company, out var tenant))
        {
            return Task.FromResult<CompanyChangeResult>(new CompanyMissing());
        }

        if (expectedVersion is not null && !string.Equals(expectedVersion, CurrentVersion, StringComparison.Ordinal))
        {
            return Task.FromResult<CompanyChangeResult>(new CompanyChangeStale());
        }

        Audit.Add((company, change(tenant)));
        _version++;
        return Task.FromResult<CompanyChangeResult>(new CompanyChangeSaved(new CompanyRecord(tenant, CurrentVersion)));
    }

    private static string Version(int version) => $"v{version}";
}
