using Attendance.Application.Clocking;
using Attendance.Application.Clocking.GetStatus;
using Attendance.Application.Clocking.GetTimesheet;
using Attendance.Domain.Shifts;
using Attendance.Domain.Time;

namespace Attendance.Api.Clocking;

public static class ClockViews
{
    public const string ClockedIn = "In";
    public const string ClockedOut = "Out";
    private const string ManualSource = "manual";

    public static ShiftResponse Shift(ShiftView shift, string timeZone)
    {
        ArgumentNullException.ThrowIfNull(shift);

        return new ShiftResponse(
            shift.Id.Value,
            shift.Status,
            shift.WorkDate,
            Time(shift.Start, timeZone),
            shift.End is { } end ? Time(end, timeZone) : null,
            shift.Status == ShiftStatus.Closed ? shift.CountedSeconds : null,
            shift.IsManual,
            shift.IsCorrected,
            shift.Version);
    }

    public static ClockTimeResponse Time(ClockTime time, string timeZone)
    {
        ArgumentNullException.ThrowIfNull(time);

        var verified = time.Source == ClockTimeSource.External;
        return new ClockTimeResponse(time.Moment, time.Moment.UtcDateTime, timeZone, verified ? time.Origin : ManualSource, verified);
    }

    public static StatusResponse Status(StatusView view)
    {
        ArgumentNullException.ThrowIfNull(view);

        return new StatusResponse(
            view.OpenShift is null ? ClockedOut : ClockedIn,
            view.OpenShift?.Start.Moment,
            view.OpenShift is { } open ? Shift(open, view.TimeZoneId) : null,
            [.. view.FlaggedShifts.Select(flagged => Shift(flagged, view.TimeZoneId))],
            view.TimeZoneId);
    }

    public static TimesheetResponse Timesheet(TimesheetView view)
    {
        ArgumentNullException.ThrowIfNull(view);

        return new TimesheetResponse(
            view.From,
            view.To,
            view.TimeZoneId,
            [.. view.Days.Select(day => new TimesheetDayResponse(day.Date, [.. day.Shifts.Select(shift => Shift(shift, view.TimeZoneId))], day.TotalSeconds))],
            view.TotalSeconds);
    }
}
