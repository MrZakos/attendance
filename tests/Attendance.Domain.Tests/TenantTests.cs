using Attendance.Domain.Identity;
using Attendance.Domain.Tenants;
using static Attendance.Domain.Tests.Moments;

namespace Attendance.Domain.Tests;

public sealed class TenantTests
{
    [Fact]
    public void NewCompanyIsActiveInItsTimeZone()
    {
        var tenant = Muster();

        tenant.Status.ShouldBe(TenantStatus.Active);
        tenant.IsActive.ShouldBeTrue();
        tenant.TimeZone.ShouldBe(Zurich);
    }

    [Fact]
    public void UnknownTimeZoneIsRejected() =>
        Should.Throw<ArgumentException>(() => new Tenant(new TenantId(Guid.NewGuid()), "Muster AG", "muster", "Europe/Atlantis", TenantSettings.Default));

    [Theory]
    [InlineData("Muster")]
    [InlineData("m")]
    [InlineData("-muster")]
    [InlineData("muster ag")]
    [InlineData("platform")]
    public void UnusableCompanyCodeIsRejected(string code) =>
        Should.Throw<ArgumentException>(() => new Tenant(new TenantId(Guid.NewGuid()), "Muster AG", code, Zurich.Id, TenantSettings.Default));

    [Fact]
    public void SuspendedCompanyCanBeResumed()
    {
        var tenant = Muster();

        tenant.Suspend();
        tenant.IsActive.ShouldBeFalse();
        tenant.Resume();

        tenant.Status.ShouldBe(TenantStatus.Active);
    }

    [Fact]
    public void DefaultsFlagShiftsAfterFourteenHoursKeepRecordsFiveYearsAndLeaveEmployeeMfaOff()
    {
        TenantSettings.Default.MissingClockOutLimit.ShouldBe(FourteenHours);
        TenantSettings.Default.RetentionYears.ShouldBe(5);
        TenantSettings.Default.RequireEmployeeMfa.ShouldBeFalse();
    }

    [Fact]
    public void RetentionShorterThanTheLegalFiveYearsIsRejected() =>
        Should.Throw<ArgumentOutOfRangeException>(() => new TenantSettings(FourteenHours, 4, requireEmployeeMfa: false));

    [Fact]
    public void MissingClockOutLimitMustBePositive() =>
        Should.Throw<ArgumentOutOfRangeException>(() => new TenantSettings(TimeSpan.Zero, 5, requireEmployeeMfa: false));

    private static Tenant Muster() => new(new TenantId(Guid.NewGuid()), "Muster AG", "muster", Zurich.Id, TenantSettings.Default);
}
