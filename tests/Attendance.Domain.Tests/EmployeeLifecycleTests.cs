using Attendance.Domain.Employees;
using Attendance.Domain.Identity;
using Attendance.Domain.Shifts;
using static Attendance.Domain.Tests.Moments;

namespace Attendance.Domain.Tests;

public sealed class EmployeeLifecycleTests
{
    [Fact]
    public void AReactivatedEmployeeMayClockAgain()
    {
        var employee = new Employee(new EmployeeId(Guid.NewGuid()), new TenantId(Guid.NewGuid()), new UserId(Guid.NewGuid()), "P-1001");
        employee.Deactivate();

        employee.Reactivate();

        employee.CanClock.ShouldBeTrue();
        employee.Status.ShouldBe(EmployeeStatus.Active);
    }

    [Fact]
    public void AnOpenShiftIsFlaggedOnceWhateverItsLength()
    {
        var shift = OpenShift("2026-11-30T08:00:00+01:00");

        shift.FlagMissingClockOut().ShouldBeTrue();
        shift.FlagMissingClockOut().ShouldBeFalse();

        shift.Status.ShouldBe(ShiftStatus.MissingClockOut);
        shift.End.ShouldBeNull();
    }

    [Fact]
    public void AClosedShiftIsNotFlagged()
    {
        var shift = OpenShift("2026-11-30T08:00:00+01:00");
        shift.Close(External("2026-11-30T12:00:00+01:00"), FourteenHours);

        shift.FlagMissingClockOut().ShouldBeFalse();

        shift.Status.ShouldBe(ShiftStatus.Closed);
    }
}
