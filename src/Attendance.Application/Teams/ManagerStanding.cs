using Attendance.Domain.Identity;

namespace Attendance.Application.Teams;

public sealed record ManagerStanding(UserId User, bool ManagesTeams);
