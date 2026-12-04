using Attendance.Application.Accounts;

namespace Attendance.Infrastructure.Demo;

public sealed record DemoUser(string SignInName, string DisplayName, string Password, AccountRole Role, string? PersonnelNumber);
