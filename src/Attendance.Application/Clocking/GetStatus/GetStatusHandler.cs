using Attendance.Application.Messaging;

namespace Attendance.Application.Clocking.GetStatus;

public sealed class GetStatusHandler(IAttendanceReads reads, IClockSettings settings) : IQueryHandler<GetStatusQuery, StatusResult>
{
    public const int FlaggedShown = 20;

    public async Task<StatusResult> HandleAsync(GetStatusQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (await reads.EmployeeAsync(query.Company, query.User, cancellationToken) is not { } standing)
        {
            return new StatusNotAnEmployee();
        }

        var zone = (await settings.GetAsync(query.Company, cancellationToken))?.TimeZoneId
            ?? throw new InvalidOperationException("The company of the session has no settings.");
        return new StatusView(
            await reads.OpenShiftAsync(query.Company, standing.Employee, cancellationToken),
            await reads.FlaggedShiftsAsync(query.Company, standing.Employee, FlaggedShown, cancellationToken),
            zone);
    }
}
