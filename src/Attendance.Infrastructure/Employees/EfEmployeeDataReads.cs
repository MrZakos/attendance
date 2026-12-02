using Attendance.Application.Audit.ListAuditEvents;
using Attendance.Application.Corrections.GetShiftHistory;
using Attendance.Application.Employees.ExportEmployeeData;
using Attendance.Domain.Audit;
using Attendance.Domain.Identity;
using Attendance.Infrastructure.Audit;
using Attendance.Infrastructure.Corrections;
using Attendance.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Attendance.Infrastructure.Employees;

internal sealed class EfEmployeeDataReads(AttendanceDbContext db) : IEmployeeDataReads
{
    public async Task<IReadOnlyList<PunchOnShift>> PunchesAsync(TenantId company, EmployeeId employee, CancellationToken cancellationToken) =>
        await HistoryProjections.Punches(db.ClockEvents.AsNoTracking().Where(punch => punch.TenantId == company && punch.EmployeeId == employee))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<CorrectionOnShift>> CorrectionsAsync(TenantId company, EmployeeId employee, CancellationToken cancellationToken) =>
        await HistoryProjections.Corrections(
                db.ShiftCorrections.AsNoTracking()
                    .Where(correction => correction.TenantId == company)
                    .Join(
                        db.Shifts.AsNoTracking().Where(shift => shift.TenantId == company && shift.EmployeeId == employee),
                        correction => correction.ShiftId,
                        shift => shift.Id,
                        (correction, _) => correction))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<AuditEntryView>> AuditEventsAsync(
        TenantId company,
        string actor,
        IReadOnlyCollection<string> entities,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entities);

        return await AuditAbout(db, company, actor, [.. entities]).Select(EfAuditReads.View).ToListAsync(cancellationToken);
    }

    internal static IQueryable<AuditEvent> AuditAbout(AttendanceDbContext db, TenantId company, string actor, string[] entities) =>
        db.AuditEvents.AsNoTracking()
            .Where(entry => entry.TenantId == company && (entry.Actor == actor || EF.Parameter(entities).Contains(entry.Entity)))
            .OrderBy(entry => entry.At)
            .ThenBy(entry => entry.Id);
}
