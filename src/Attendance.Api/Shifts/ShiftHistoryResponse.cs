using Attendance.Api.Clocking;

namespace Attendance.Api.Shifts;

public sealed record ShiftHistoryResponse(ShiftResponse Shift, PunchResponse[] Punches, CorrectionResponse[] Corrections);
