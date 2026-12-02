using Attendance.Domain.Shifts;

namespace Attendance.Api.Clocking;

public sealed record ShiftResponse(
    Guid ShiftId,
    ShiftStatus Status,
    DateOnly WorkDate,
    ClockTimeResponse ClockIn,
    ClockTimeResponse? ClockOut,
    long? DurationSeconds,
    bool Manual,
    bool Corrected,
    string Version);
