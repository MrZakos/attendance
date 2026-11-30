using System.Globalization;
using Attendance.Domain.Identity;
using Attendance.Domain.Shifts;
using Attendance.Domain.Time;
using NodaTime;

namespace Attendance.Domain.Tests;

internal static class Moments
{
    public static readonly DateTimeZone Zurich = DateTimeZoneProviders.Tzdb["Europe/Zurich"];

    public static readonly TimeSpan FourteenHours = TimeSpan.FromHours(14);

    public static DateTimeOffset At(string isoWithOffset) =>
        DateTimeOffset.Parse(isoWithOffset, CultureInfo.InvariantCulture, DateTimeStyles.None);

    public static ClockTime External(string isoWithOffset) => ClockTime.External(At(isoWithOffset), "time.now");

    public static Shift OpenShift(string clockIn) =>
        Shift.Open(new ShiftId(Guid.NewGuid()), new TenantId(Guid.NewGuid()), new EmployeeId(Guid.NewGuid()), External(clockIn));
}
