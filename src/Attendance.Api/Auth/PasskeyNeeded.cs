using Attendance.Infrastructure.Accounts;

namespace Attendance.Api.Auth;

public sealed record PasskeyNeeded(AttendanceUser User) : SignInStep;
