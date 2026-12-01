using Attendance.Infrastructure.Accounts;

namespace Attendance.Api.Auth;

public sealed record AuthenticatorCodeNeeded(AttendanceUser User) : SignInStep;
