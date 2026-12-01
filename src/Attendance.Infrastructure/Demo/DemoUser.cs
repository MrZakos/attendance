namespace Attendance.Infrastructure.Demo;

public sealed record DemoUser(string SignInName, string DisplayName, string Password, string? AuthenticatorKey, string? PersonnelNumber);
