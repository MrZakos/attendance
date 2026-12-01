using Attendance.Domain.Identity;
using Attendance.Domain.Shifts;
using static Attendance.Domain.Tests.Moments;

namespace Attendance.Domain.Tests;

public sealed class ClockEventTests
{
    [Fact]
    public void PunchKeepsTheProviderEvidence()
    {
        var clockEvent = Punch(TimeSpan.FromMilliseconds(212), """{"datetime":"2026-11-30T08:00:00.123456+01:00"}""");

        clockEvent.Provider.ShouldBe("time.now");
        clockEvent.RoundTrip.ShouldBe(TimeSpan.FromMilliseconds(212));
        clockEvent.OccurredAt.ShouldBe(At("2026-11-30T08:00:00.123456+01:00"));
    }

    [Fact]
    public void NegativeRoundTripIsRejected() =>
        Should.Throw<ArgumentOutOfRangeException>(() => Punch(TimeSpan.FromMilliseconds(-1), "{}"));

    [Fact]
    public void PunchWithoutTheProviderResponseIsRejected() =>
        Should.Throw<ArgumentException>(() => Punch(TimeSpan.FromMilliseconds(212), " "));

    private static ClockEvent Punch(TimeSpan roundTrip, string providerResponse) =>
        new(
            new ClockEventId(Guid.NewGuid()),
            new TenantId(Guid.NewGuid()),
            new EmployeeId(Guid.NewGuid()),
            new ShiftId(Guid.NewGuid()),
            ClockEventKind.In,
            At("2026-11-30T08:00:00.123456+01:00"),
            Zurich.Id,
            "time.now",
            roundTrip,
            TimeSpan.FromMilliseconds(40),
            providerResponse,
            Guid.NewGuid());
}
