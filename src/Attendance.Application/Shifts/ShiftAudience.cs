using Attendance.Domain.Identity;

namespace Attendance.Application.Shifts;

public sealed record ShiftAudience(UserId Actor, bool Everyone);
