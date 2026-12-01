using Attendance.Domain.Employees;
using Attendance.Domain.Identity;

namespace Attendance.Domain.Tests;

public sealed class EmployeeTests
{
    [Fact]
    public void NewEmployeesMayClock()
    {
        var employee = new Employee(new EmployeeId(Guid.NewGuid()), new TenantId(Guid.NewGuid()), new UserId(Guid.NewGuid()), "P-1001");

        employee.CanClock.ShouldBeTrue();
    }

    [Fact]
    public void DeactivatedEmployeesMayNotClock()
    {
        var employee = new Employee(new EmployeeId(Guid.NewGuid()), new TenantId(Guid.NewGuid()), new UserId(Guid.NewGuid()), "P-1001");

        employee.Deactivate();

        employee.CanClock.ShouldBeFalse();
        employee.Status.ShouldBe(EmployeeStatus.Inactive);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void PersonnelNumberIsRequired(string personnelNumber) =>
        Should.Throw<ArgumentException>(() => new Employee(new EmployeeId(Guid.NewGuid()), new TenantId(Guid.NewGuid()), new UserId(Guid.NewGuid()), personnelNumber));
}
