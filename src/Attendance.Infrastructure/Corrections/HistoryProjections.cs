using System.Linq.Expressions;
using Attendance.Application.Corrections.GetShiftHistory;
using Attendance.Domain.Shifts;

namespace Attendance.Infrastructure.Corrections;

internal static class HistoryProjections
{
    private static readonly Expression<Func<ClockEvent, PunchOnShift>> Punch =
        punch => new PunchOnShift(punch.ShiftId, new PunchView(punch.Kind, punch.OccurredAt, punch.Provider));

    private static readonly Expression<Func<ShiftCorrection, CorrectionOnShift>> Correction =
        correction => new CorrectionOnShift(
            correction.ShiftId,
            new CorrectionView(correction.Kind, correction.Before, correction.After, correction.Reason, correction.ActorUserId, null, correction.CreatedAtUtc));

    public static IQueryable<PunchOnShift> Punches(IQueryable<ClockEvent> events) =>
        events.OrderBy(punch => punch.OccurredAt).Select(Punch);

    public static IQueryable<CorrectionOnShift> Corrections(IQueryable<ShiftCorrection> corrections) =>
        corrections.OrderBy(correction => correction.CreatedAtUtc).ThenBy(correction => correction.Id).Select(Correction);
}
