using Attendance.Domain.Identity;

namespace Attendance.Application.Teams;

public sealed record TeamManagersChange(TeamResult Result, IReadOnlyCollection<UserId> CompanyManagers);
