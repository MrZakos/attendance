using System.Globalization;
using Attendance.Application.Clocking;
using Attendance.Application.Idempotency;
using Attendance.Domain.Shifts;

namespace Attendance.Application.Tests;

internal sealed class FakeClockAnswers : IClockAnswers
{
    public IdempotencyResponse Shift(int status, Shift shift, string timeZoneId) =>
        new(status, string.Create(CultureInfo.InvariantCulture, $"shift:{shift.Id.Value:N}:{shift.Status}"));

    public IdempotencyResponse Problem(int status, string code, string title) => new(status, code);
}
