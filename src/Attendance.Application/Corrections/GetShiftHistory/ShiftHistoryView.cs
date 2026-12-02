using Attendance.Application.Clocking;

namespace Attendance.Application.Corrections.GetShiftHistory;

public sealed record ShiftHistoryView(
    ShiftView Shift,
    string TimeZoneId,
    IReadOnlyList<PunchView> Punches,
    IReadOnlyList<CorrectionView> Corrections) : ShiftHistoryResult;
