using Attendance.Application.Audit.ListAuditEvents;
using Attendance.Application.Corrections.GetShiftHistory;
using Attendance.Application.Employees.ExportEmployeeData;
using Attendance.Domain.Identity;
using Attendance.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Attendance.Infrastructure.Employees;

internal sealed class EfEmployeeDataReads(AttendanceDbContext db) : IEmployeeDataReads
{
    public async Task<IReadOnlyList<EmployeePunch>> PunchesAsync(TenantId company, EmployeeId employee, CancellationToken cancellationToken) =>
        await db.ClockEvents.AsNoTracking()
            .Where(punch => punch.TenantId == company && punch.EmployeeId == employee)
            .OrderBy(punch => punch.OccurredAt)
            .Select(punch => new EmployeePunch(punch.ShiftId, new PunchView(punch.Kind, punch.OccurredAt, punch.Provider)))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<EmployeeCorrection>> CorrectionsAsync(TenantId company, EmployeeId employee, CancellationToken cancellationToken) =>
        await db.ShiftCorrections.AsNoTracking()
            .Where(correction => correction.TenantId == company)
            .Join(
                db.Shifts.AsNoTracking().Where(shift => shift.TenantId == company && shift.EmployeeId == employee),
                correction => correction.ShiftId,
                shift => shift.Id,
                (correction, _) => correction)
            .OrderBy(correction => correction.CreatedAtUtc)
            .ThenBy(correction => correction.Id)
            .Select(correction => new EmployeeCorrection(
                correction.ShiftId,
                new CorrectionView(correction.Kind, correction.Before, correction.After, correction.Reason, correction.ActorUserId, null, correction.CreatedAtUtc)))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<AuditEntryView>> AuditEventsAsync(
        TenantId company,
        string actor,
        IReadOnlyCollection<string> entities,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entities);

        var wanted = entities.ToArray();
        return await db.AuditEvents.AsNoTracking()
            .Where(entry => entry.TenantId == company && (entry.Actor == actor || EF.Parameter(wanted).Contains(entry.Entity)))
            .OrderBy(entry => entry.At)
            .ThenBy(entry => entry.Id)
            .Select(entry => new AuditEntryView(entry.Id, entry.At, entry.Actor, entry.Action, entry.Entity, entry.Data, entry.CorrelationId))
            .ToListAsync(cancellationToken);
    }
}
