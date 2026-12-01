using Attendance.Domain.Accounts;
using Attendance.Domain.Identity;

namespace Attendance.Application.Accounts;

public sealed record NewAccount(TenantId? Company, SignInName SignInName, string DisplayName, AccountRole Role);
