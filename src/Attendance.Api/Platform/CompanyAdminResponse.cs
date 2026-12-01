namespace Attendance.Api.Platform;

public sealed record CompanyAdminResponse(Guid UserId, string SignInName, string ActivationCode, DateTimeOffset ExpiresAt);
