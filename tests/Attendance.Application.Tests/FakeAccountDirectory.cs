using Attendance.Application.Accounts;
using Attendance.Application.Audit;
using Attendance.Domain.Accounts;
using Attendance.Domain.Identity;

namespace Attendance.Application.Tests;

internal sealed class FakeAccountDirectory : IAccountDirectory
{
    public HashSet<TenantId> CompaniesWithActivatedAdmin { get; } = [];

    public Dictionary<string, AccountCreated> Accounts { get; } = new(StringComparer.Ordinal);

    public Dictionary<TenantId, string> PendingAdmins { get; } = [];

    public List<AuditEntry> PlatformAudit { get; } = [];

    public Task<CreateAccountResult> CreateAsync(NewAccount account, CancellationToken cancellationToken)
    {
        var name = account.SignInName.ToString();
        if (Accounts.ContainsKey(name))
        {
            return Task.FromResult<CreateAccountResult>(new SignInNameInUse());
        }

        var created = NewCode(new UserId(Guid.NewGuid()));
        Accounts[name] = created;
        return Task.FromResult<CreateAccountResult>(created);
    }

    public Task<CompanyAdminInvitation> InviteCompanyAdminAsync(
        TenantId company,
        SignInName signInName,
        string displayName,
        Func<AdminInvited, AuditEntry> describe,
        CancellationToken cancellationToken)
    {
        if (CompaniesWithActivatedAdmin.Contains(company))
        {
            return Task.FromResult<CompanyAdminInvitation>(new ActiveAdminExists());
        }

        var name = signInName.ToString();
        var pending = PendingAdmins.GetValueOrDefault(company);
        var renewing = string.Equals(pending, name, StringComparison.Ordinal);
        if (!renewing && Accounts.ContainsKey(name))
        {
            return Task.FromResult<CompanyAdminInvitation>(new AdminNameInUse());
        }

        var user = renewing ? Accounts[name].UserId : new UserId(Guid.NewGuid());
        var created = NewCode(user);
        Accounts[name] = created;
        PendingAdmins[company] = name;
        var invited = new AdminInvited(user, created.ActivationCode, pending is null || renewing ? [] : [pending]);
        PlatformAudit.Add(describe(invited));
        return Task.FromResult<CompanyAdminInvitation>(invited);
    }

    private static AccountCreated NewCode(UserId user) =>
        new(user, new IssuedActivationCode(Guid.NewGuid().ToString("N")[..12], DateTimeOffset.UnixEpoch.AddHours(72)));
}
