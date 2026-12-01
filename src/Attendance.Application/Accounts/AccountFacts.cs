namespace Attendance.Application.Accounts;

public sealed record AccountFacts(string SignInName, string DisplayName, bool Activated, bool Active, string Version);
