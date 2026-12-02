using System.Globalization;
using Attendance.Domain.Identity;
using Attendance.Domain.Shifts;
using Attendance.Domain.Time;

namespace Attendance.Application.Clocking;

public sealed record ShiftView(
    ShiftId Id,
    ShiftStatus Status,
    DateOnly WorkDate,
    ClockTime Start,
    ClockTime? End,
    TimeSpan? Duration,
    bool IsManual,
    bool IsCorrected,
    int Revision)
{
    public long CountedSeconds => Status == ShiftStatus.Closed && Duration is { } duration ? duration.Ticks / TimeSpan.TicksPerSecond : 0;

    public string Version => FormatVersion(Revision);

    public static string FormatVersion(int revision) => revision.ToString(CultureInfo.InvariantCulture);

    public static ShiftView From(Shift shift)
    {
        ArgumentNullException.ThrowIfNull(shift);

        return new ShiftView(shift.Id, shift.Status, shift.WorkDate, shift.Start, shift.End, shift.Duration, shift.IsManual, shift.IsCorrected, shift.Revision);
    }
}
