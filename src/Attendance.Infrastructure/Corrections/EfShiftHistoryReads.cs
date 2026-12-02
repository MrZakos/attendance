using Attendance.Application.Clocking;
using Attendance.Application.Corrections.GetShiftHistory;
using Attendance.Domain.Identity;
using Attendance.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Attendance.Infrastructure.Corrections;

internal sealed class EfShiftHistoryReads(AttendanceDbContext db) : IShiftHistoryReads
{
    public async Task<ShiftView?> ShiftAsync(TenantId company, ShiftId shift, CancellationToken cancellationToken) =>
        await db.Shifts.AsNoTracking().SingleOrDefaultAsync(candidate => candidate.TenantId == company && candidate.Id == shift, cancellationToken) is { } found
            ? ShiftView.From(found)
            : null;

    public async Task<IReadOnlyList<PunchView>> PunchesAsync(TenantId company, ShiftId shift, CancellationToken cancellationToken) =>
        await db.ClockEvents.AsNoTracking()
            .Where(punch => punch.TenantId == company && punch.ShiftId == shift)
            .OrderBy(punch => punch.OccurredAt)
            .Select(punch => new PunchView(punch.Kind, punch.OccurredAt, punch.Provider))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<CorrectionView>> CorrectionsAsync(TenantId company, ShiftId shift, CancellationToken cancellationToken) =>
        await db.ShiftCorrections.AsNoTracking()
            .Where(correction => correction.TenantId == company && correction.ShiftId == shift)
            .OrderBy(correction => correction.CreatedAtUtc)
            .ThenBy(correction => correction.Id)
            .Select(correction => new CorrectionView(
                correction.Kind,
                correction.Before,
                correction.After,
                correction.Reason,
                correction.ActorUserId,
                null,
                correction.CreatedAtUtc))
            .ToListAsync(cancellationToken);
}
