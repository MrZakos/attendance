using Attendance.Application.Audit.ListAuditEvents;
using Attendance.Application.Corrections.GetShiftHistory;
using Attendance.Domain.Identity;

namespace Attendance.Application.Employees.ExportEmployeeData;

public interface IEmployeeDataReads
{
    Task<IReadOnlyList<PunchOnShift>> PunchesAsync(TenantId company, EmployeeId employee, CancellationToken cancellationToken);

    Task<IReadOnlyList<CorrectionOnShift>> CorrectionsAsync(TenantId company, EmployeeId employee, CancellationToken cancellationToken);

    Task<IReadOnlyList<AuditEntryView>> AuditEventsAsync(TenantId company, string actor, IReadOnlyCollection<string> entities, CancellationToken cancellationToken);
}
