using Attendance.Application.Audit.ListAuditEvents;
using Attendance.Application.Corrections.GetShiftHistory;
using Attendance.Application.Employees.ExportEmployeeData;
using Attendance.Domain.Identity;

namespace Attendance.Application.Tests;

internal sealed class FakeEmployeeDataReads : IEmployeeDataReads
{
    public List<PunchOnShift> Punches { get; } = [];

    public List<CorrectionOnShift> Corrections { get; } = [];

    public List<AuditEntryView> AuditEntries { get; } = [];

    public bool FailAuditRead { get; set; }

    public Task<IReadOnlyList<PunchOnShift>> PunchesAsync(TenantId company, EmployeeId employee, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<PunchOnShift>>(Punches);

    public Task<IReadOnlyList<CorrectionOnShift>> CorrectionsAsync(TenantId company, EmployeeId employee, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<CorrectionOnShift>>(Corrections);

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
