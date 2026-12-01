using Attendance.Domain.Identity;

namespace Attendance.Application.Accounts;

public sealed record AccountCreated(UserId UserId, IssuedActivationCode ActivationCode) : CreateAccountResult;
