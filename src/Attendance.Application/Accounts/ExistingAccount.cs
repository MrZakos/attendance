using Attendance.Domain.Identity;

namespace Attendance.Application.Accounts;

public sealed record ExistingAccount(UserId User, bool PendingEmployee);
