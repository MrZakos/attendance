namespace Attendance.Api.Employees;

public sealed record ActivationCodeResponse(Guid EmployeeId, string SignInName, string ActivationCode, DateTimeOffset ActivationCodeExpiresAt);
