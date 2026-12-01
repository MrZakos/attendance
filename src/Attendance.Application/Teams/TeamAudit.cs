using System.Text.Json;
using Attendance.Application.Audit;
using Attendance.Domain.Identity;

namespace Attendance.Application.Teams;

public static class TeamAudit
{
    public static AuditEntry Entry(UserId admin, string action, TeamId team, object data) =>
        new(AuditActors.User(admin), action, AuditActors.Team(team), JsonSerializer.Serialize(data));
}
