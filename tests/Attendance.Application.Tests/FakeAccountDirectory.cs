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

    public HashSet<string> UnavailableNames { get; } = new(StringComparer.Ordinal);

    public HashSet<UserId> ActivatedUsers { get; } = [];

    public HashSet<UserId> EmployeeUsers { get; } = [];

    public List<AuditEntry> PlatformAudit { get; } = [];

    private readonly Dictionary<UserId, int> _versions = [];

    public Dictionary<UserId, string> DisplayNames { get; } = [];

    public Dictionary<UserId, AccountExport> Exports { get; } = [];

    public HashSet<UserId> Inactive { get; } = [];

    public int LockedRuns { get; private set; }

    public int Descriptions { get; private set; }

    public int RoleSyncs { get; private set; }

    public HashSet<UserId> Managers { get; } = [];

    public HashSet<UserId> Authenticators { get; } = [];

    public Dictionary<UserId, int> Passkeys { get; } = [];

    public List<UserId> PasswordResets { get; } = [];

    public bool RepeatLockedWork { get; set; }

    public async Task<T> UnderCompanyLockAsync<T>(TenantId company, Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken)
    {
        LockedRuns++;
        var outcome = await work(cancellationToken);
        return RepeatLockedWork ? await work(cancellationToken) : outcome;
    }

    public Task<IReadOnlyDictionary<UserId, AccountFacts>> DescribeAsync(
        TenantId company,
        IReadOnlyCollection<UserId> users,
        CancellationToken cancellationToken)
    {
        Descriptions++;
        return Task.FromResult<IReadOnlyDictionary<UserId, AccountFacts>>(users.Distinct().Where(user => Accounts.Values.Any(account => account.UserId == user)).ToDictionary(
            user => user,
            user => new AccountFacts(
                Accounts.First(entry => entry.Value.UserId == user).Key,
                DisplayNames.GetValueOrDefault(user, string.Empty),
                ActivatedUsers.Contains(user),
                !Inactive.Contains(user),
                $"a{_versions.GetValueOrDefault(user)}")));
    }

    public Task RenameAsync(TenantId company, UserId user, string displayName, CancellationToken cancellationToken)
    {
        DisplayNames[user] = displayName;
        _versions[user] = _versions.GetValueOrDefault(user) + 1;
        return Task.CompletedTask;
    }

    public Task SetActiveAsync(TenantId company, UserId user, bool active, CancellationToken cancellationToken)
    {
        if (active ? Inactive.Remove(user) : Inactive.Add(user))
        {
            _versions[user] = _versions.GetValueOrDefault(user) + 1;
        }

        return Task.CompletedTask;
    }

    public Task<PasswordResetIssued?> ResetPasswordAsync(TenantId company, UserId user, CancellationToken cancellationToken)
    {
        if (Inactive.Contains(user))
        {
            return Task.FromResult<PasswordResetIssued?>(null);
        }

        PasswordResets.Add(user);
        _versions[user] = _versions.GetValueOrDefault(user) + 1;
        var renewed = NewCode(user);
        Accounts[Accounts.First(entry => entry.Value.UserId == user).Key] = renewed;
        return Task.FromResult<PasswordResetIssued?>(new PasswordResetIssued(renewed.ActivationCode, Passkeys.Remove(user, out var passkeys) ? passkeys : 0));
    }

    public Task<SecondFactorRemoval?> ResetSecondFactorAsync(TenantId company, UserId user, CancellationToken cancellationToken)
    {
        if (Inactive.Contains(user))
        {
            return Task.FromResult<SecondFactorRemoval?>(null);
        }

        _versions[user] = _versions.GetValueOrDefault(user) + 1;
        var removal = new SecondFactorRemoval(Authenticators.Remove(user), Passkeys.Remove(user, out var passkeys) ? passkeys : 0);
        return Task.FromResult<SecondFactorRemoval?>(removal);
    }

    public Task SyncManagerRolesAsync(TenantId company, IReadOnlyCollection<UserId> managers, CancellationToken cancellationToken)
    {
        RoleSyncs++;
        Managers.Clear();
        Managers.UnionWith(managers);
        return Task.CompletedTask;
    }

    public Task<CreateAccountResult> CreateAsync(NewAccount account, CancellationToken cancellationToken)
    {
        var name = account.SignInName.ToString();
        if (Accounts.ContainsKey(name))
        {
            return Task.FromResult<CreateAccountResult>(new SignInNameInUse());
        }

        var created = NewCode(new UserId(Guid.NewGuid()));
        Accounts[name] = created;
        if (account.Role == AccountRole.Employee)
        {
            EmployeeUsers.Add(created.UserId);
        }

        return Task.FromResult<CreateAccountResult>(created);
    }

    public Task<IReadOnlyDictionary<string, ExistingAccount>> FindManyAsync(
        TenantId company,
        IReadOnlyCollection<SignInName> names,
        CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<string, ExistingAccount>>(names
            .Select(name => name.ToString())
            .Distinct(StringComparer.Ordinal)
            .Where(Accounts.ContainsKey)
            .ToDictionary(
                name => name,
                name => new ExistingAccount(Accounts[name].UserId, IsPendingEmployee(name)),
                StringComparer.Ordinal));

    private bool IsPendingEmployee(string name)
    {
        var user = Accounts[name].UserId;
        return EmployeeUsers.Contains(user) && !ActivatedUsers.Contains(user) && !Inactive.Contains(user) && !UnavailableNames.Contains(name);
    }

    public Task<UserId?> FindAsync(SignInName signInName, CancellationToken cancellationToken) =>
        Task.FromResult<UserId?>(Accounts.TryGetValue(signInName.ToString(), out var account) ? account.UserId : null);

    public Task<EmployeeAccountResult> ProvideEmployeeAccountAsync(
        TenantId company,
        SignInName signInName,
        string displayName,
        CancellationToken cancellationToken)
    {
        var name = signInName.ToString();
        var renewed = Accounts.TryGetValue(name, out var existing);
        if (UnavailableNames.Contains(name) || (renewed && !IsPendingEmployee(name)))
        {
            return Task.FromResult<EmployeeAccountResult>(new EmployeeAccountUnavailable());
        }

        var provided = existing ?? NewCode(new UserId(Guid.NewGuid()));
        Accounts[name] = provided;
        EmployeeUsers.Add(provided.UserId);
        DisplayNames[provided.UserId] = displayName;
        return Task.FromResult<EmployeeAccountResult>(new EmployeeAccountProvided(provided.UserId, renewed));
    }

    public Task<EmployeeCodeResult> IssuePendingEmployeeCodeAsync(TenantId company, UserId user, CancellationToken cancellationToken)
    {
        var name = Accounts.FirstOrDefault(entry => entry.Value.UserId == user).Key;
        if (name is null || !IsPendingEmployee(name))
        {
            return Task.FromResult<EmployeeCodeResult>(new EmployeeCodeRefused());
        }

        var renewed = NewCode(user);
        Accounts[name] = renewed;
        return Task.FromResult<EmployeeCodeResult>(new EmployeeCodeIssued(renewed.ActivationCode));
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

    public Task<AccountExport?> ExportAsync(TenantId company, UserId user, CancellationToken cancellationToken) =>
        Task.FromResult(Exports.GetValueOrDefault(user));
}
