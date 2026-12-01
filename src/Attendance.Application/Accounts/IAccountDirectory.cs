using Attendance.Application.Audit;
using Attendance.Domain.Accounts;
using Attendance.Domain.Identity;

namespace Attendance.Application.Accounts;

public interface IAccountDirectory
{
    Task<CreateAccountResult> CreateAsync(NewAccount account, CancellationToken cancellationToken);

    Task<CompanyAdminInvitation> InviteCompanyAdminAsync(
        TenantId company,
        SignInName signInName,
        string displayName,
        Func<AdminInvited, AuditEntry> describe,
        CancellationToken cancellationToken);
}
