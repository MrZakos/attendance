using System.Security.Cryptography;
using Attendance.Application.Accounts;
using Attendance.Application.Audit;
using Attendance.Application.Identity;
using Attendance.Domain.Accounts;
using Attendance.Domain.Identity;
using Attendance.Infrastructure.Audit;
using Attendance.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;

namespace Attendance.Infrastructure.Accounts;

internal sealed class AccountDirectory(
    AccountsDbContext db,
    UserManager<AttendanceUser> users,
    ActivationCodeService codes,
    IIdGenerator ids,
    TimeProvider clock) : IAccountDirectory
{
    private const int SecurityStampBytes = 20;
    private const int UnusablePasswordBytes = 32;

    public async Task<CreateAccountResult> CreateAsync(NewAccount account, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(account);

        CreateAccountResult outcome = new SignInNameInUse();
        await db.InTransactionAsync(async token =>
        {
            if (await CreateUserAsync(account) is not { } user)
            {
                outcome = new SignInNameInUse();
                return false;
            }

            outcome = new AccountCreated(new UserId(user.Id), await codes.IssueNewWithinTransactionAsync(user.Id, token));
            return true;
        }, cancellationToken);
        return outcome;
    }

    public async Task<UserId?> FindAsync(SignInName signInName, CancellationToken cancellationToken) =>
        await users.FindByNameAsync(signInName.ToString()) is { } user ? new UserId(user.Id) : null;

    public async Task<IReadOnlyDictionary<string, ExistingAccount>> FindManyAsync(
        TenantId company,
        IReadOnlyCollection<SignInName> names,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(names);

        var wanted = names.Select(name => users.NormalizeName(name.ToString())).Distinct(StringComparer.Ordinal).ToList();
        var employeeRole = AccountRoles.Ids[AccountRoles.Employee];
        var found = await db.Users.AsNoTracking()
            .Where(user => wanted.Contains(user.NormalizedUserName!))
            .Select(user => new
            {
                user.Id,
                user.UserName,
                Pending = user.TenantId == company.Value
                    && user.PasswordHash == null
                    && user.IsActive
                    && db.UserRoles.Any(membership => membership.UserId == user.Id && membership.RoleId == employeeRole),
            })
            .ToListAsync(cancellationToken);
        return found.ToDictionary(user => user.UserName!, user => new ExistingAccount(new UserId(user.Id), user.Pending), StringComparer.Ordinal);
    }

    public async Task<EmployeeAccountResult> ProvideEmployeeAccountAsync(
        TenantId company,
        SignInName signInName,
        string displayName,
        CancellationToken cancellationToken)
    {
        EmployeeAccountResult outcome = new EmployeeAccountUnavailable();
        await db.InTransactionAsync(async token =>
        {
            await AccountLocks.TakeCompanyLockAsync(db, company, token);
            if (await users.FindByNameAsync(signInName.ToString()) is not { } existing)
            {
                var created = await CreateUserAsync(new NewAccount(company, signInName, displayName, AccountRole.Employee))
                    ?? throw new InvalidOperationException("The employee sign-in name was taken during the add.");
                outcome = new EmployeeAccountProvided(new UserId(created.Id), Renewed: false);
                return true;
            }

            if (!await IsPendingEmployeeAsync(existing, company))
            {
                outcome = new EmployeeAccountUnavailable();
                return false;
            }

            existing.DisplayName = displayName;
            Ensure(await users.UpdateAsync(existing), "Renaming an employee account");
            outcome = new EmployeeAccountProvided(new UserId(existing.Id), Renewed: true);
            return true;
        }, cancellationToken);
        return outcome;
    }

    public async Task<EmployeeCodeResult> IssuePendingEmployeeCodeAsync(TenantId company, UserId user, CancellationToken cancellationToken)
    {
        EmployeeCodeResult outcome = new EmployeeCodeRefused();
        await db.InTransactionAsync(async token =>
        {
            await AccountLocks.TakeCompanyLockAsync(db, company, token);
            if (await users.FindByIdAsync(user.Value.ToString()) is not { } account || !await IsPendingEmployeeAsync(account, company))
            {
                outcome = new EmployeeCodeRefused();
                return false;
            }

            outcome = new EmployeeCodeIssued(await codes.IssueNewWithinTransactionAsync(account.Id, token));
            return true;
        }, cancellationToken);
        return outcome;
    }

    public async Task<T> UnderCompanyLockAsync<T>(TenantId company, Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(work);

        var outcome = default(T)!;
        await db.InTransactionAsync(async token =>
        {
            await AccountLocks.TakeCompanyLockAsync(db, company, token);
            outcome = await work(token);
            return true;
        }, cancellationToken);
        return outcome;
    }

    public async Task SyncManagerRolesAsync(TenantId company, IReadOnlyCollection<UserId> managers, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(managers);

        EnsureLocked();

        var role = AccountRoles.Ids[AccountRoles.Manager];
        var wanted = managers.Select(manager => manager.Value).Distinct().ToList();
        var members = await db.Users.Where(user => user.TenantId == company.Value && wanted.Contains(user.Id)).CountAsync(cancellationToken);
        if (members != wanted.Count)
        {
            throw new InvalidOperationException("A manager's account belongs to another company.");
        }

        var holders = await (from membership in db.UserRoles
                             join user in db.Users on membership.UserId equals user.Id
                             where membership.RoleId == role && user.TenantId == company.Value
                             select membership.UserId).ToListAsync(cancellationToken);
        var removed = holders.Where(holder => !wanted.Contains(holder)).ToList();
        if (removed.Count > 0)
        {
            await db.UserRoles.Where(membership => membership.RoleId == role && removed.Contains(membership.UserId)).ExecuteDeleteAsync(cancellationToken);
        }

        db.UserRoles.AddRange(wanted.Except(holders).Select(user => new IdentityUserRole<Guid> { UserId = user, RoleId = role }));
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyDictionary<UserId, AccountFacts>> DescribeAsync(
        TenantId company,
        IReadOnlyCollection<UserId> users,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(users);

        var wanted = users.Select(user => user.Value).ToList();
        var found = await db.Users.AsNoTracking()
            .Where(user => user.TenantId == company.Value && wanted.Contains(user.Id))
            .Select(user => new { user.Id, user.UserName, user.DisplayName, Activated = user.PasswordHash != null, user.IsActive, user.ConcurrencyStamp })
            .ToListAsync(cancellationToken);
        return found.ToDictionary(
            user => new UserId(user.Id),
            user => new AccountFacts(user.UserName ?? string.Empty, user.DisplayName, user.Activated, user.IsActive, user.ConcurrencyStamp ?? string.Empty));
    }

    public async Task<AccountExport?> ExportAsync(TenantId company, UserId user, CancellationToken cancellationToken)
    {
        var account = await db.Users.AsNoTracking()
            .Where(candidate => candidate.Id == user.Value && candidate.TenantId == company.Value)
            .Select(candidate => new { candidate.TwoFactorEnabled, candidate.LockoutEnd, candidate.AccessFailedCount })
            .SingleOrDefaultAsync(cancellationToken);
        if (account is null)
        {
            return null;
        }

        var tokens = await db.UserTokens.AsNoTracking()
            .Where(token => token.UserId == user.Value
                && token.LoginProvider == AttendanceUserStore.IdentityTokenProvider
                && (token.Name == AttendanceUserStore.AuthenticatorKeyToken || token.Name == AttendanceUserStore.RecoveryCodesToken))
            .Select(token => new { token.Name, token.Value })
            .ToListAsync(cancellationToken);
        var recoveryCodes = tokens.FirstOrDefault(token => string.Equals(token.Name, AttendanceUserStore.RecoveryCodesToken, StringComparison.Ordinal))?.Value;
        return new AccountExport(
            await RolesOfAsync(user, cancellationToken),
            account.TwoFactorEnabled,
            tokens.Any(token => string.Equals(token.Name, AttendanceUserStore.AuthenticatorKeyToken, StringComparison.Ordinal) && !string.IsNullOrEmpty(token.Value)),
            recoveryCodes?.Split(';', StringSplitOptions.RemoveEmptyEntries).Length ?? 0,
            account.LockoutEnd,
            account.AccessFailedCount,
            await PasskeysOfAsync(user, cancellationToken),
            await SessionsOfAsync(user, cancellationToken),
            await CodesOfAsync(user, cancellationToken));
    }

    public async Task RenameAsync(TenantId company, UserId user, string displayName, CancellationToken cancellationToken)
    {
        EnsureLocked();
        await db.Users
            .Where(account => account.Id == user.Value && account.TenantId == company.Value)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(account => account.DisplayName, displayName)
                    .SetProperty(account => account.ConcurrencyStamp, Guid.NewGuid().ToString()),
                cancellationToken);
    }

    public async Task SetActiveAsync(TenantId company, UserId user, bool active, CancellationToken cancellationToken)
    {
        EnsureLocked();
        await db.Users
            .Where(account => account.Id == user.Value && account.TenantId == company.Value && account.IsActive != active)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(account => account.IsActive, active)
                    .SetProperty(account => account.ConcurrencyStamp, Guid.NewGuid().ToString()),
                cancellationToken);
        if (!active)
        {
            await db.AuthSessions.Where(session => session.UserId == user.Value).ExecuteDeleteAsync(cancellationToken);
        }
    }

    public async Task<PasswordResetIssued?> ResetPasswordAsync(TenantId company, UserId user, CancellationToken cancellationToken)
    {
        EnsureLocked();
        var unusable = users.PasswordHasher.HashPassword(new AttendanceUser(), Convert.ToBase64String(RandomNumberGenerator.GetBytes(UnusablePasswordBytes)));
        var reset = await EndAccessAsync(
            company,
            user,
            setters => setters
                .SetProperty(account => account.PasswordHash, account => account.PasswordHash == null ? null : unusable)
                .SetProperty(account => account.AccessFailedCount, 0)
                .SetProperty(account => account.LockoutEnd, (DateTimeOffset?)null),
            cancellationToken);
        if (!reset)
        {
            return null;
        }

        var passkeys = await RemovePasskeysAsync(user, cancellationToken);
        return new PasswordResetIssued(await codes.IssueNewWithinTransactionAsync(user.Value, cancellationToken), passkeys);
    }

    public async Task<SecondFactorRemoval?> ResetSecondFactorAsync(TenantId company, UserId user, CancellationToken cancellationToken)
    {
        EnsureLocked();
        if (!await EndAccessAsync(company, user, setters => setters.SetProperty(account => account.TwoFactorEnabled, false), cancellationToken))
        {
            return null;
        }

        var authenticator = await db.UserTokens
            .Where(token => token.UserId == user.Value
                && token.LoginProvider == AttendanceUserStore.IdentityTokenProvider
                && token.Name == AttendanceUserStore.AuthenticatorKeyToken)
            .ExecuteDeleteAsync(cancellationToken) > 0;
        await db.UserTokens
            .Where(token => token.UserId == user.Value
                && ((token.LoginProvider == AttendanceUserStore.IdentityTokenProvider && token.Name == AttendanceUserStore.RecoveryCodesToken)
                    || (token.LoginProvider == TotpReplay.StateProvider && token.Name == AuthenticatorEnrollment.PendingKeyToken)))
            .ExecuteDeleteAsync(cancellationToken);
        return new SecondFactorRemoval(authenticator, await RemovePasskeysAsync(user, cancellationToken));
    }

    private Task<int> RemovePasskeysAsync(UserId user, CancellationToken cancellationToken) =>
        db.UserPasskeys.Where(passkey => passkey.UserId == user.Value).ExecuteDeleteAsync(cancellationToken);

    private async Task<bool> EndAccessAsync(
        TenantId company,
        UserId user,
        Action<UpdateSettersBuilder<AttendanceUser>> change,
        CancellationToken cancellationToken)
    {
        var securityStamp = Base32.Encode(RandomNumberGenerator.GetBytes(SecurityStampBytes));
        var changed = await db.Users
            .Where(account => account.Id == user.Value && account.TenantId == company.Value && account.IsActive)
            .ExecuteUpdateAsync(
                setters =>
                {
                    change(setters);
                    setters
                        .SetProperty(account => account.SecurityStamp, securityStamp)
                        .SetProperty(account => account.ConcurrencyStamp, Guid.NewGuid().ToString());
                },
                cancellationToken) == 1;
        if (changed)
        {
            await db.AuthSessions.Where(session => session.UserId == user.Value).ExecuteDeleteAsync(cancellationToken);
        }

        return changed;
    }

    private void EnsureLocked()
    {
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Accounts of a company change only under the company lock.");
        }
    }

    private async Task<bool> IsPendingEmployeeAsync(AttendanceUser account, TenantId company) =>
        account.TenantId == company.Value
        && account.PasswordHash is null
        && account.IsActive
        && await users.IsInRoleAsync(account, AccountRoles.Employee);

    public async Task<CompanyAdminInvitation> InviteCompanyAdminAsync(
        TenantId company,
        SignInName signInName,
        string displayName,
        Func<AdminInvited, AuditEntry> describe,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(describe);

        CompanyAdminInvitation outcome = new ActiveAdminExists();
        await db.InTransactionAsync(async token =>
        {
            await AccountLocks.TakeCompanyLockAsync(db, company, token);
            var adminRole = AccountRoles.Ids[AccountRoles.CompanyAdmin];
            var admins = await (from user in db.Users
                                join membership in db.UserRoles on user.Id equals membership.UserId
                                where user.TenantId == company.Value && membership.RoleId == adminRole
                                select user).ToListAsync(token);
            if (admins.Exists(admin => admin.PasswordHash is not null && admin.IsActive))
            {
                outcome = new ActiveAdminExists();
                return false;
            }

            var name = signInName.ToString();
            var invited = admins.Find(admin => admin.PasswordHash is null && string.Equals(admin.UserName, name, StringComparison.Ordinal));
            if (invited is null && await users.FindByNameAsync(name) is not null)
            {
                outcome = new AdminNameInUse();
                return false;
            }

            var cancelled = admins.Where(admin => admin.PasswordHash is null && admin.IsActive && admin.Id != invited?.Id).ToList();
            foreach (var pending in cancelled)
            {
                pending.IsActive = false;
                Ensure(await users.UpdateAsync(pending), "Cancelling an admin invitation");
                await codes.RevokeWithinTransactionAsync(pending.Id, token);
            }

            if (invited is { IsActive: false })
            {
                invited.IsActive = true;
                Ensure(await users.UpdateAsync(invited), "Renewing an admin invitation");
            }

            invited ??= await CreateUserAsync(new NewAccount(company, signInName, displayName, AccountRole.CompanyAdmin))
                ?? throw new InvalidOperationException("The admin sign-in name was taken during the invitation.");
            var result = new AdminInvited(
                new UserId(invited.Id),
                await codes.IssueNewWithinTransactionAsync(invited.Id, token),
                [.. cancelled.Select(admin => admin.UserName ?? string.Empty)]);
            db.PlatformAuditEvents.Add(AuditRecords.Platform(describe(result), ids, clock));
            await db.SaveChangesAsync(token);
            outcome = result;
            return true;
        }, cancellationToken);
        return outcome;
    }

    private async Task<AttendanceUser?> CreateUserAsync(NewAccount account)
    {
        var user = new AttendanceUser
        {
            Id = ids.NewId(),
            UserName = account.SignInName.ToString(),
            TenantId = account.Company?.Value,
            DisplayName = account.DisplayName,
            IsActive = true,
            LockoutEnabled = true,
        };
        var created = await users.CreateAsync(user);
        if (!created.Succeeded)
        {
            if (created.Errors.Any(error => string.Equals(error.Code, nameof(IdentityErrorDescriber.DuplicateUserName), StringComparison.Ordinal)))
            {
                return null;
            }

            throw new InvalidOperationException($"Account creation failed: {string.Join(", ", created.Errors.Select(error => error.Code))}");
        }

        Ensure(await users.AddToRoleAsync(user, AccountRoles.NameOf(account.Role)), "Role assignment");
        return user;
    }

    private static void Ensure(IdentityResult result, string operation)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException($"{operation} failed: {string.Join(", ", result.Errors.Select(error => error.Code))}");
        }
    }

    private static DateTimeOffset Utc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));

    private static DateTimeOffset? Utc(DateTime? value) => value is { } known ? Utc(known) : null;

    private async Task<IReadOnlyList<string>> RolesOfAsync(UserId user, CancellationToken cancellationToken) =>
        await db.UserRoles.AsNoTracking()
            .Where(link => link.UserId == user.Value)
            .Join(db.Roles, link => link.RoleId, role => role.Id, (_, role) => role.Name ?? string.Empty)
            .OrderBy(name => name)
            .ToListAsync(cancellationToken);

    private async Task<IReadOnlyList<PasskeyRecord>> PasskeysOfAsync(UserId user, CancellationToken cancellationToken) =>
        [.. (await db.UserPasskeys.AsNoTracking().Where(passkey => passkey.UserId == user.Value).ToListAsync(cancellationToken))
            .Select(passkey => new PasskeyRecord(passkey.Data.Name, passkey.Data.CreatedAt))
            .OrderBy(passkey => passkey.CreatedAt)];

    private async Task<IReadOnlyList<SessionRecord>> SessionsOfAsync(UserId user, CancellationToken cancellationToken) =>
        [.. (await db.AuthSessions.AsNoTracking()
            .Where(session => session.UserId == user.Value)
            .OrderBy(session => session.SignedInAtUtc)
            .Select(session => new { session.SignedInAtUtc, session.ExpiresAtUtc })
            .ToListAsync(cancellationToken))
            .Select(session => new SessionRecord(Utc(session.SignedInAtUtc), Utc(session.ExpiresAtUtc)))];

    private async Task<IReadOnlyList<ActivationCodeRecord>> CodesOfAsync(UserId user, CancellationToken cancellationToken) =>
        [.. (await db.ActivationCodes.AsNoTracking()
            .Where(code => code.UserId == user.Value)
            .OrderBy(code => code.CreatedAtUtc)
            .Select(code => new { code.CreatedAtUtc, code.ExpiresAtUtc, code.UsedAtUtc, code.RevokedAtUtc })
            .ToListAsync(cancellationToken))
            .Select(code => new ActivationCodeRecord(Utc(code.CreatedAtUtc), Utc(code.ExpiresAtUtc), Utc(code.UsedAtUtc), Utc(code.RevokedAtUtc)))];
}
