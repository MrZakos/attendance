using Attendance.Domain.Identity;

namespace Attendance.Application.Corrections.GetShiftHistory;

public sealed record CorrectionOnShift(ShiftId Shift, CorrectionView Correction);
