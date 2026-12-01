namespace Attendance.Api.Employees;

public sealed record EmployeeAddedResponse(
    Guid EmployeeId,
    string PersonnelNumber,
    string DisplayName,
    string SignInName,
    string ActivationCode,
    DateTimeOffset ActivationCodeExpiresAt);
