using Attendance.Domain.Time;
using NodaTime;
using static Attendance.Domain.Tests.Moments;

namespace Attendance.Domain.Tests;

public sealed class ManualTimeResolverTests
{
    private static readonly Offset Cet = Offset.FromHours(1);
    private static readonly Offset Cest = Offset.FromHours(2);

    [Fact]
    public void RepeatedAutumnHourWithoutAnOffsetAsksForCetOrCest()
    {
        var result = ManualTimeResolver.Resolve(new LocalDateTime(2026, 10, 25, 2, 30), Zurich, null);

        var ambiguous = result.ShouldBeOfType<AmbiguousLocalTime>();
        ambiguous.EarlierOffset.ShouldBe(Cest);
        ambiguous.LaterOffset.ShouldBe(Cet);
    }

    [Fact]
    public void RepeatedAutumnHourWithCestResolvesToTheFirstPass()
    {
        var result = ManualTimeResolver.Resolve(new LocalDateTime(2026, 10, 25, 2, 30), Zurich, Cest);

        result.ShouldBeOfType<ResolvedManualTime>().Moment.ShouldBe(At("2026-10-25T02:30:00+02:00"));
    }

    [Fact]
    public void RepeatedAutumnHourWithCetResolvesToTheSecondPass()
    {
        var result = ManualTimeResolver.Resolve(new LocalDateTime(2026, 10, 25, 2, 30), Zurich, Cet);

        result.ShouldBeOfType<ResolvedManualTime>().Moment.ShouldBe(At("2026-10-25T02:30:00+01:00"));
    }

    [Fact]
    public void SkippedSpringHourIsRejected()
    {
        var result = ManualTimeResolver.Resolve(new LocalDateTime(2026, 3, 29, 2, 30), Zurich, null);

        result.ShouldBeOfType<SkippedLocalTime>();
    }

    [Fact]
    public void CetStatedForASummerTimeIsRejected()
    {
        var result = ManualTimeResolver.Resolve(new LocalDateTime(2026, 7, 15, 10, 0), Zurich, Cet);

        result.ShouldBeOfType<OffsetNotValidForLocalTime>().StatedOffset.ShouldBe(Cet);
    }

    [Fact]
    public void OrdinaryTimeNeedsNoOffset()
    {
        var result = ManualTimeResolver.Resolve(new LocalDateTime(2026, 11, 30, 8, 0), Zurich, null);

        result.ShouldBeOfType<ResolvedManualTime>().Moment.ShouldBe(At("2026-11-30T08:00:00+01:00"));
    }
}
