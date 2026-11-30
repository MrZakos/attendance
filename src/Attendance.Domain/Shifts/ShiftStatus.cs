namespace Attendance.Domain.Shifts;

public enum ShiftStatus
{
    Open = 0,
    Closed = 1,
    MissingClockOut = 2,
    Voided = 3,
}
