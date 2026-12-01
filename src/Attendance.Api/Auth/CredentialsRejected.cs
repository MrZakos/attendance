using Attendance.Infrastructure.Accounts;

namespace Attendance.Api.Auth;

public sealed record CredentialsRejected(AttendanceUser? User) : SignInStep;
