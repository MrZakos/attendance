namespace Attendance.Infrastructure.Accounts;

public sealed record AccountActivated(Guid UserId, Guid? Company) : ActivationResult;
