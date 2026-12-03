using Attendance.Domain.Identity;

namespace Attendance.Application.Shifts.ListPeople;

public sealed record ReachablePerson(EmployeeId Employee, string PersonnelNumber, string? DisplayName, TeamId? Team, bool Active);
