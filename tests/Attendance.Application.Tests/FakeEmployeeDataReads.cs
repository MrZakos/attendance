using Attendance.Application.Audit.ListAuditEvents;
using Attendance.Application.Employees.ExportEmployeeData;
using Attendance.Domain.Identity;

namespace Attendance.Application.Tests;

internal sealed class FakeEmployeeDataReads : IEmployeeDataReads
{
    public List<EmployeePunch> Punches { get; } = [];

    public List<EmployeeCorrection> Corrections { get; } = [];

    public List<AuditEntryView> AuditEntries { get; } = [];

    public bool FailAuditRead { get; set; }

    public Task<IReadOnlyList<EmployeePunch>> PunchesAsync(TenantId company, EmployeeId employee, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<EmployeePunch>>(Punches);

    public Task<IReadOnlyList<EmployeeCorrection>> CorrectionsAsync(TenantId company, EmployeeId employee, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<EmployeeCorrection>>(Corrections);

    public Task<IReadOnlyList<AuditEntryView>> AuditEventsAsync(TenantId company, string actor, IReadOnlyCollection<string> entities, CancellationToken cancellationToken)
    {
        if (FailAuditRead)
        {
            throw new InvalidOperationException("The audit read failed.");
        }

        return Task.FromResult<IReadOnlyList<AuditEntryView>>(
            [.. AuditEntries.Where(entry => string.Equals(entry.Actor, actor, StringComparison.Ordinal) || entities.Contains(entry.Entity, StringComparer.Ordinal))]);
    }
}
