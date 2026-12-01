using Attendance.Domain.Identity;

namespace Attendance.Application.Accounts;

public sealed record AdminInvited(UserId UserId, IssuedActivationCode ActivationCode, IReadOnlyList<string> Cancelled) : CompanyAdminInvitation;
