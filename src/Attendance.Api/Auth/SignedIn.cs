using Attendance.Infrastructure.Accounts;

namespace Attendance.Api.Auth;

public sealed record SignedIn(AttendanceUser User, bool SecondFactorPending) : SignInStep;
