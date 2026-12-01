using System.Text.Json;
using Attendance.Api.Json;
using Attendance.Application.Clocking;
using Attendance.Application.Idempotency;
using Attendance.Domain.Shifts;

namespace Attendance.Api.Clocking;

public sealed class JsonClockAnswers : IClockAnswers
{
    public IdempotencyResponse Shift(int status, Shift shift, string timeZoneId) =>
        new(status, JsonSerializer.Serialize(ClockViews.Shift(ShiftView.From(shift), timeZoneId), ApiJsonContext.Default.ShiftResponse));

    public IdempotencyResponse Problem(int status, string code, string title) =>
        new(status, JsonSerializer.Serialize(new StoredProblem(title, status, code), ApiJsonContext.Default.StoredProblem));
}
