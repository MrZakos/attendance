using Attendance.Application.Audit;
using Attendance.Domain.Accounts;
using Attendance.Domain.Identity;

namespace Attendance.Application.Accounts;

public interface IAccountDirectory
{
    Task<CreateAccountResult> CreateAsync(NewAccount account, CancellationToken cancellationToken);

    Task<UserId?> FindAsync(SignInName signInName, CancellationToken cancellationToken);

    Task<IReadOnlyDictionary<string, ExistingAccount>> FindManyAsync(TenantId company, IReadOnlyCollection<SignInName> names, CancellationToken cancellationToken);

    Task<EmployeeAccountResult> ProvideEmployeeAccountAsync(
        TenantId company,
        SignInName signInName,
        string displayName,
        CancellationToken cancellationToken);

    Task<EmployeeCodeResult> IssuePendingEmployeeCodeAsync(TenantId company, UserId user, CancellationToken cancellationToken);

    Task<T> UnderCompanyLockAsync<T>(TenantId company, Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken);

    Task SyncManagerRolesAsync(TenantId company, IReadOnlyCollection<UserId> managers, CancellationToken cancellationToken);

    Task<IReadOnlyDictionary<UserId, AccountFacts>> DescribeAsync(TenantId company, IReadOnlyCollection<UserId> users, CancellationToken cancellationToken);

    Task<AccountExport?> ExportAsync(TenantId company, UserId user, CancellationToken cancellationToken);

    Task RenameAsync(TenantId company, UserId user, string displayName, CancellationToken cancellationToken);

    Task SetActiveAsync(TenantId company, UserId user, bool active, CancellationToken cancellationToken);

    Task<PasswordResetIssued?> ResetPasswordAsync(TenantId company, UserId user, CancellationToken cancellationToken);

    Task<SecondFactorRemoval?> ResetSecondFactorAsync(TenantId company, UserId user, CancellationToken cancellationToken);

    Task<CompanyAdminInvitation> InviteCompanyAdminAsync(
        TenantId company,
        SignInName signInName,
        string displayName,
        Func<AdminInvited, AuditEntry> describe,
        CancellationToken cancellationToken);
}
