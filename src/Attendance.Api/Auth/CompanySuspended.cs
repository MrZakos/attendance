using Attendance.Infrastructure.Accounts;

namespace Attendance.Api.Auth;

public sealed record CompanySuspended(AttendanceUser User) : SignInStep;
