using Attendance.Application.Idempotency;
using Attendance.Domain.Shifts;

namespace Attendance.Application.Clocking;

public interface IClockAnswers
{
    IdempotencyResponse Shift(int status, Shift shift, string timeZoneId);

    IdempotencyResponse Problem(int status, string code, string title);
}
