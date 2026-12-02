using Attendance.Domain.Identity;
using Attendance.Domain.Shifts;
using Attendance.Domain.Time;
using static Attendance.Domain.Tests.Moments;

namespace Attendance.Domain.Tests;

public sealed class ShiftEditTests
{
    private const string Author = "user:7d1c";
    private static readonly TenantId Company = new(Guid.NewGuid());
    private static readonly EmployeeId Person = new(Guid.NewGuid());

    [Fact]
    public void AManualShiftIsClosedAndMarkedManual()
    {
        var shift = AddManual("2026-11-30T08:00:00+01:00", "2026-11-30T16:30:00+01:00");

        shift.Status.ShouldBe(ShiftStatus.Closed);
        shift.IsManual.ShouldBeTrue();
        shift.IsCorrected.ShouldBeFalse();
        shift.Duration.ShouldBe(TimeSpan.FromHours(8.5));
        shift.WorkDate.ShouldBe(new DateOnly(2026, 11, 30));
        shift.Start.Source.ShouldBe(ClockTimeSource.Manual);
        shift.Revision.ShouldBe(0);
    }

    [Theory]
    [InlineData("2026-03-28T22:00:00+01:00", "2026-03-29T06:00:00+02:00", 7)]
    [InlineData("2026-10-24T22:00:00+02:00", "2026-10-25T06:00:00+01:00", 9)]
    [InlineData("2026-10-25T02:30:00+02:00", "2026-10-25T02:30:00+01:00", 1)]
    [InlineData("2027-03-27T22:00:00+01:00", "2027-03-28T06:00:00+02:00", 7)]
    [InlineData("2027-10-30T22:00:00+02:00", "2027-10-31T06:00:00+01:00", 9)]
    [InlineData("2027-10-31T02:30:00+02:00", "2027-10-31T02:30:00+01:00", 1)]
    public void AManualShiftAcrossAClockChangeCountsRealHours(string start, string end, int hours) =>
        AddManual(start, end).Duration.ShouldBe(TimeSpan.FromHours(hours));

    [Theory]
    [InlineData("2026-11-30T08:00:00+01:00", "2026-11-30T08:00:00+01:00")]
    [InlineData("2026-11-30T08:00:00+01:00", "2026-11-30T07:59:00+01:00")]
    public void AManualShiftMustEndAfterItStarts(string start, string end) =>
        Shift.AddManual(NewId(), Company, Person, Manual(start), Manual(end)).ShouldBeOfType<ShiftEndNotAfterStart>();

    [Fact]
    public void AnEditedShiftMustBeShorterThanADay()
    {
        Shift.AddManual(NewId(), Company, Person, Manual("2026-11-30T08:00:00+01:00"), Manual("2026-12-01T08:00:00+01:00"))
            .ShouldBeOfType<ShiftTooLong>().Longest.ShouldBe(Shift.LongestEditedShift);
        Shift.AddManual(NewId(), Company, Person, Manual("2026-11-30T08:00:00+01:00"), Manual("2026-12-01T07:59:00+01:00"))
            .ShouldBeOfType<ShiftEdited>();
    }

    [Fact]
    public void CorrectingTheEndClosesAFlaggedShift()
    {
        var shift = OpenShift("2026-11-30T08:00:00+01:00");
        shift.FlagMissingClockOut();

        shift.Correct(null, Manual("2026-11-30T17:00:00+01:00")).ShouldBeOfType<ShiftEdited>();

        shift.Status.ShouldBe(ShiftStatus.Closed);
        shift.Duration.ShouldBe(TimeSpan.FromHours(9));
        shift.IsCorrected.ShouldBeTrue();
        shift.IsManual.ShouldBeFalse();
        shift.Revision.ShouldBe(2);
    }

    [Fact]
    public void CorrectingTheStartOfAnOpenShiftKeepsItOpenAndMovesItsWorkDate()
    {
        var shift = OpenShift("2026-12-01T00:30:00+01:00");

        shift.Correct(Manual("2026-11-30T23:30:00+01:00"), null).ShouldBeOfType<ShiftEdited>();

        shift.Status.ShouldBe(ShiftStatus.Open);
        shift.WorkDate.ShouldBe(new DateOnly(2026, 11, 30));
        shift.End.ShouldBeNull();
        shift.Duration.ShouldBeNull();
    }

    [Fact]
    public void CorrectingTheStartOfAClosedShiftRecomputesItsLength()
    {
        var shift = AddManual("2026-11-30T08:00:00+01:00", "2026-11-30T16:00:00+01:00");

        shift.Correct(Manual("2026-11-30T09:00:00+01:00"), null).ShouldBeOfType<ShiftEdited>();

        shift.Duration.ShouldBe(TimeSpan.FromHours(7));
        shift.Revision.ShouldBe(1);
    }

    [Fact]
    public void ACorrectedStartMayNotPassTheEnd()
    {
        var shift = AddManual("2026-11-30T08:00:00+01:00", "2026-11-30T16:00:00+01:00");

        shift.Correct(Manual("2026-11-30T16:30:00+01:00"), null).ShouldBeOfType<ShiftEndNotAfterStart>();

        shift.Start.Moment.ShouldBe(At("2026-11-30T08:00:00+01:00"));
        shift.IsCorrected.ShouldBeFalse();
        shift.Revision.ShouldBe(0);
    }

    [Fact]
    public void AVoidedShiftKeepsItsTimesAndCannotBeChangedAgain()
    {
        var shift = AddManual("2026-11-30T08:00:00+01:00", "2026-11-30T16:00:00+01:00");

        shift.Void().ShouldBeOfType<ShiftEdited>();

        shift.Status.ShouldBe(ShiftStatus.Voided);
        shift.Duration.ShouldBe(TimeSpan.FromHours(8));
        shift.Void().ShouldBeOfType<ShiftAlreadyVoided>();
        shift.Correct(null, Manual("2026-11-30T17:00:00+01:00")).ShouldBeOfType<ShiftAlreadyVoided>();
        shift.Revision.ShouldBe(1);
    }

    [Fact]
    public void AnOpenShiftCanBeVoided()
    {
        var shift = OpenShift("2026-11-30T08:00:00+01:00");

        shift.Void().ShouldBeOfType<ShiftEdited>();

        shift.Status.ShouldBe(ShiftStatus.Voided);
        shift.End.ShouldBeNull();
    }

    [Fact]
    public void EveryChangeRaisesTheRevision()
    {
        var shift = OpenShift("2026-11-30T08:00:00+01:00");
        shift.Revision.ShouldBe(0);

        shift.FlagMissingClockOut().ShouldBeTrue();
        shift.FlagMissingClockOut().ShouldBeFalse();
        shift.Revision.ShouldBe(1);

        shift.Close(External("2026-11-30T16:00:00+01:00"), FourteenHours).ShouldBeOfType<ShiftClosed>();
        shift.Revision.ShouldBe(2);
    }

    [Fact]
    public void AClockOutPastTheLimitFlagsOnce()
    {
        var shift = OpenShift("2026-11-30T08:00:00+01:00");

        shift.Close(External("2026-11-30T23:00:00+01:00"), FourteenHours).ShouldBeOfType<ShiftExceededLimit>();
        shift.Close(External("2026-11-30T23:30:00+01:00"), FourteenHours).ShouldBeOfType<ShiftExceededLimit>();

        shift.Status.ShouldBe(ShiftStatus.MissingClockOut);
        shift.Revision.ShouldBe(1);
    }

    private static ShiftId NewId() => new(Guid.NewGuid());

    private static ClockTime Manual(string isoWithOffset) => ClockTime.Manual(At(isoWithOffset), Author);

    private static Shift AddManual(string start, string end) =>
        Shift.AddManual(NewId(), Company, Person, Manual(start), Manual(end)).ShouldBeOfType<ShiftEdited>().Shift;
}
