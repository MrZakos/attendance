using Attendance.Infrastructure.Accounts;

namespace Attendance.Api.Auth;

public sealed record AccountInactive(AttendanceUser User) : SignInStep;
