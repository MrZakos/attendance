using Attendance.Domain.Identity;

namespace Attendance.Application.Employees;

public sealed record EmployeeDeactivation(IReadOnlyList<ShiftId> FlaggedShifts, IReadOnlyList<TeamId> ManagedTeams);
