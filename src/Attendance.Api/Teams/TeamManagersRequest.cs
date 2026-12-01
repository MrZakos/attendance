namespace Attendance.Api.Teams;

public sealed record TeamManagersRequest(IReadOnlyList<Guid>? EmployeeIds);
