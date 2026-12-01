using Attendance.Application.Messaging;

namespace Attendance.Application.Clocking.GetTimesheet;

public sealed class GetTimesheetHandler(IAttendanceReads reads, IClockSettings settings) : IQueryHandler<GetTimesheetQuery, TimesheetResult>
{
    public const int LongestRangeDays = 31;

    public async Task<TimesheetResult> HandleAsync(GetTimesheetQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        var days = query.To.DayNumber - query.From.DayNumber + 1;
        if (days is < 1 or > LongestRangeDays)
        {
            return new TimesheetRangeRejected("to");
        }

        if (await reads.EmployeeAsync(query.Company, query.User, cancellationToken) is not { } standing)
        {
            return new TimesheetNotAnEmployee();
        }

        var zone = (await settings.GetAsync(query.Company, cancellationToken))?.TimeZoneId
            ?? throw new InvalidOperationException("The company of the session has no settings.");
        var shifts = await reads.ShiftsAsync(query.Company, standing.Employee, query.From, query.To, cancellationToken);
        var sheet = Enumerable.Range(0, days)
            .Select(offset => query.From.AddDays(offset))
            .Select(date =>
            {
                var worked = shifts.Where(shift => shift.WorkDate == date).OrderBy(shift => shift.Start.Moment).ToList();
                return new TimesheetDay(date, worked, worked.Sum(shift => shift.CountedSeconds));
            })
            .ToList();
        return new TimesheetView(query.From, query.To, zone, sheet, sheet.Sum(day => day.TotalSeconds));
    }
}
