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
        [.. (await HistoryProjections.Punches(db.ClockEvents.AsNoTracking().Where(punch => punch.TenantId == company && punch.ShiftId == shift))
            .ToListAsync(cancellationToken))
            .Select(punch => punch.Punch)];

    public async Task<IReadOnlyList<CorrectionView>> CorrectionsAsync(TenantId company, ShiftId shift, CancellationToken cancellationToken) =>
        [.. (await HistoryProjections.Corrections(db.ShiftCorrections.AsNoTracking().Where(correction => correction.TenantId == company && correction.ShiftId == shift))
            .ToListAsync(cancellationToken))
            .Select(correction => correction.Correction)];
}
