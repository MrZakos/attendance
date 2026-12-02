using Attendance.Domain.Identity;
using Attendance.Domain.Shifts;

namespace Attendance.Application.Corrections.GetShiftHistory;

public sealed record CorrectionView(
    ShiftCorrectionKind Kind,
    string? Before,
    string After,
    string Reason,
    UserId Actor,
    string? ActorName,
    DateTimeOffset At);
