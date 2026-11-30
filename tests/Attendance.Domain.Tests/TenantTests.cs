using Attendance.Domain.Identity;
using Attendance.Domain.Tenants;
using static Attendance.Domain.Tests.Moments;

namespace Attendance.Domain.Tests;

public sealed class TenantTests
{
    [Fact]
    public void NewCompanyIsActiveInItsTimeZone()
    {
        var tenant = new Tenant(new TenantId(Guid.NewGuid()), "Muster AG", Zurich.Id, TenantSettings.Default);

        tenant.Status.ShouldBe(TenantStatus.Active);
        tenant.TimeZone.ShouldBe(Zurich);
    }

    [Fact]
    public void UnknownTimeZoneIsRejected() =>
        Should.Throw<ArgumentException>(() => new Tenant(new TenantId(Guid.NewGuid()), "Muster AG", "Europe/Atlantis", TenantSettings.Default));

    [Fact]
    public void DefaultsFlagShiftsAfterFourteenHoursAndKeepRecordsFiveYears()
    {
        TenantSettings.Default.MissingClockOutLimit.ShouldBe(FourteenHours);
        TenantSettings.Default.RetentionYears.ShouldBe(5);
    }

    [Fact]
    public void RetentionShorterThanTheLegalFiveYearsIsRejected() =>
        Should.Throw<ArgumentOutOfRangeException>(() => new TenantSettings(FourteenHours, 4));

    [Fact]
    public void MissingClockOutLimitMustBePositive() =>
        Should.Throw<ArgumentOutOfRangeException>(() => new TenantSettings(TimeSpan.Zero, 5));
}
