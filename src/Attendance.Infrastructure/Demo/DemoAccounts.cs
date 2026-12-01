using System.Linq.Expressions;
using System.Text.Json;
using Attendance.Application.Accounts;
using Attendance.Application.Audit;
using Attendance.Application.Companies;
using Attendance.Application.Employees;
using Attendance.Application.Identity;
using Attendance.Application.Platform.CreateCompany;
using Attendance.Application.Teams;
using Attendance.Application.Tenancy;
using Attendance.Domain.Accounts;
using Attendance.Domain.Employees;
using Attendance.Domain.Identity;
using Attendance.Domain.Teams;
using Attendance.Domain.Tenants;
using Attendance.Infrastructure.Accounts;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Attendance.Infrastructure.Demo;

public sealed partial class DemoAccounts(
    IServiceScopeFactory scopes,
    ICompanyRegistry companies,
    IAuditLog audit,
    IIdGenerator ids,
    TimeProvider clock,
    ILogger<DemoAccounts> logger)
{
    private const int MostAttempts = 3;
    private const string CompanyCreated = "company.created";
    private const string CompanyEntityPrefix = "Company/";
    private static readonly string Actor = AuditActors.System("demo-accounts");
    private static readonly TenantId Company = DemoCredentials.CompanyId;
    private readonly ILogger<DemoAccounts> _logger = logger;

    public async Task EnsureAsync(CancellationToken cancellationToken)
    {
        await EnsureCompanyAsync(cancellationToken);
        await EnsureTeamAsync(cancellationToken);
        await EnsureAccountAsync(DemoCredentials.Operator, null, AccountRole.Operator, cancellationToken);
        await EnsureAccountAsync(DemoCredentials.Admin, Company, AccountRole.CompanyAdmin, cancellationToken);
        var manager = await EnsureEmployeeAsync(DemoCredentials.Manager, cancellationToken);
        var employee = await EnsureEmployeeAsync(DemoCredentials.Employee, cancellationToken);
        await EnsureManagersAsync(manager, employee, cancellationToken);
        foreach (var person in DemoCredentials.All)
        {
            await RepairAsync(person, cancellationToken);
        }
    }

    public async Task RetireAsync(CancellationToken cancellationToken)
    {
        var retired = new List<string>();
        List<string> failed;
        try
        {
            failed = await RetireStepsAsync(retired, cancellationToken);
        }
        finally
        {
            if (retired.Count > 0)
            {
                await audit.WritePlatformAsync(Entry("demo.retired", "Platform", new { Retired = retired }), CancellationToken.None);
                LogRetired(retired);
            }
        }

        if (failed.Count > 0)
        {
            throw new InvalidOperationException($"These companies created by the demo operator could not be suspended: {string.Join(", ", failed)}.");
        }
    }

    private async Task<List<string>> RetireStepsAsync(List<string> retired, CancellationToken cancellationToken)
    {
        if (await SetOperatorActiveAsync(active: false, cancellationToken))
        {
            retired.Add(DemoCredentials.Operator.SignInName);
        }

        if (await companies.FindAsync(Company, cancellationToken) is { } record)
        {
            await using var scope = CompanyScope();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<AttendanceUser>>();
            var accounts = scope.ServiceProvider.GetRequiredService<IAccountDirectory>();
            foreach (var person in new[] { DemoCredentials.Admin, DemoCredentials.Manager, DemoCredentials.Employee })
            {
                if (await users.FindByNameAsync(person.SignInName) is { IsActive: true } user && user.TenantId == Company.Value)
                {
                    await SetActiveAsync(accounts, new UserId(user.Id), active: false, cancellationToken);
                    retired.Add(person.SignInName);
                }
            }

            if (record.Company.IsActive && await ChangeCompanyAsync(Company, tenant => tenant.Suspend(), "demo.company-suspended", cancellationToken))
            {
                retired.Add(DemoCredentials.CompanyCode);
            }
        }

        return await SuspendVisitorCompaniesAsync(retired, cancellationToken);
    }

    private async Task EnsureCompanyAsync(CancellationToken cancellationToken)
    {
        if (await companies.FindAsync(Company, cancellationToken) is not { } record)
        {
            var entry = Entry("demo.company-created", AuditActors.Company(Company), new { Code = DemoCredentials.CompanyCode });
            var tenant = new Tenant(Company, DemoCredentials.CompanyName, DemoCredentials.CompanyCode, CreateCompanyHandler.DefaultTimeZone, TenantSettings.Default);
            if (!await companies.TryAddAsync(tenant, entry, cancellationToken))
            {
                throw new InvalidOperationException($"The company code '{DemoCredentials.CompanyCode}' belongs to another company, so the demo accounts cannot be set up.");
            }

            await audit.WritePlatformAsync(entry, CancellationToken.None);
            LogCompanyCreated(DemoCredentials.CompanyCode);
            return;
        }

        if (!record.Company.IsActive || record.Company.Settings != TenantSettings.Default)
        {
            await ChangeCompanyAsync(
                Company,
                tenant =>
                {
                    tenant.Resume();
                    tenant.ChangeSettings(TenantSettings.Default);
                },
                "demo.company-restored",
                cancellationToken);
        }
    }

    private async Task<List<string>> SuspendVisitorCompaniesAsync(List<string> retired, CancellationToken cancellationToken)
    {
        var failed = new List<string>();
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountsDbContext>();
        var name = DemoCredentials.Operator.SignInName;
        var demoOperator = await db.Users
            .Where(user => user.UserName == name && user.TenantId == null)
            .Select(user => (Guid?)user.Id)
            .FirstOrDefaultAsync(cancellationToken);
        if (demoOperator is not { } id)
        {
            return failed;
        }

        var actor = AuditActors.Operator(new UserId(id));
        var created = await db.PlatformAuditEvents
            .Where(entry => entry.Actor == actor && entry.Action == CompanyCreated)
            .Select(entry => entry.Entity)
            .ToListAsync(cancellationToken);
        foreach (var entity in created.Distinct(StringComparer.Ordinal))
        {
            if (!entity.StartsWith(CompanyEntityPrefix, StringComparison.Ordinal)
                || !Guid.TryParseExact(entity[CompanyEntityPrefix.Length..], "N", out var value)
                || new TenantId(value) == Company
                || await companies.FindAsync(new TenantId(value), cancellationToken) is not { Company.IsActive: true } visitor)
            {
                continue;
            }

            try
            {
                await ChangeCompanyAsync(visitor.Company.Id, tenant => tenant.Suspend(), "demo.visitor-company-suspended", cancellationToken);
                retired.Add(visitor.Company.Code);
            }
            catch (InvalidOperationException)
            {
                failed.Add(visitor.Company.Code);
            }
        }

        return failed;
    }

    private async Task<bool> ChangeCompanyAsync(TenantId company, Action<Tenant> change, string action, CancellationToken cancellationToken)
    {
        for (var attempt = 1; attempt <= MostAttempts; attempt++)
        {
            var record = await companies.FindAsync(company, cancellationToken)
                ?? throw new InvalidOperationException("A company disappeared while the demo changed it.");
            var result = await companies.ChangeAsync(
                company,
                record.Version,
                tenant =>
                {
                    change(tenant);
                    return Entry(action, AuditActors.Company(company), new { Status = tenant.Status.ToString() });
                },
                cancellationToken);
            if (result is CompanyChangeSaved)
            {
                return true;
            }
        }

        throw new InvalidOperationException("A company kept changing while the demo changed it.");
    }

    private async Task EnsureTeamAsync(CancellationToken cancellationToken)
    {
        await using var scope = CompanyScope();
        var teams = scope.ServiceProvider.GetRequiredService<ITeamDirectory>();
        if (await teams.ExistsAsync(Company, DemoCredentials.TeamId, cancellationToken))
        {
            return;
        }

        var team = new Team(DemoCredentials.TeamId, Company, DemoCredentials.TeamName);
        var added = await teams.AddAsync(team, Entry("demo.team-created", AuditActors.Team(team.Id), new { team.Name }), cancellationToken);
        if (added is not TeamAnswered)
        {
            throw new InvalidOperationException($"The demo team could not be created: {added.GetType().Name}.");
        }
    }

    private async Task EnsureAccountAsync(DemoUser person, TenantId? company, AccountRole role, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        if (await scope.ServiceProvider.GetRequiredService<UserManager<AttendanceUser>>().FindByNameAsync(person.SignInName) is not null)
        {
            return;
        }

        var created = await scope.ServiceProvider.GetRequiredService<IAccountDirectory>()
            .CreateAsync(new NewAccount(company, NameOf(person), person.DisplayName, role), cancellationToken);
        if (created is not AccountCreated)
        {
            throw new InvalidOperationException($"The demo account {person.SignInName} could not be created.");
        }
    }

    private async Task<EmployeeId> EnsureEmployeeAsync(DemoUser person, CancellationToken cancellationToken)
    {
        await using var scope = CompanyScope();
        var services = scope.ServiceProvider;
        var accounts = services.GetRequiredService<IAccountDirectory>();
        var roster = services.GetRequiredService<IEmployeeRoster>();
        var user = await EmployeeAccountAsync(person, services, cancellationToken);
        var number = person.PersonnelNumber ?? throw new InvalidOperationException($"{person.SignInName} has no personnel number.");
        if (await roster.FindByPersonnelNumberAsync(Company, number, cancellationToken) is not { } link)
        {
            var employee = new Employee(new EmployeeId(ids.NewId()), Company, user, number);
            employee.AssignTo(DemoCredentials.TeamId);
            var entry = Entry("demo.employee-created", AuditActors.Employee(employee.Id), new { person.SignInName, PersonnelNumber = number });
            if (await roster.AddAsync(employee, entry, cancellationToken) is not EmployeeSaved)
            {
                throw new InvalidOperationException($"The demo employee {person.SignInName} could not be added.");
            }

            return employee.Id;
        }

        if (link.User != user)
        {
            throw new InvalidOperationException($"The personnel number {number} belongs to another account than {person.SignInName}.");
        }

        await accounts.UnderCompanyLockAsync(Company, token => RestoreEmploymentAsync(roster, link.Employee, token), cancellationToken);
        return link.Employee;
    }

    private static async Task<UserId> EmployeeAccountAsync(DemoUser person, IServiceProvider services, CancellationToken cancellationToken)
    {
        if (await services.GetRequiredService<UserManager<AttendanceUser>>().FindByNameAsync(person.SignInName) is { } existing)
        {
            return existing.TenantId == Company.Value
                ? new UserId(existing.Id)
                : throw new InvalidOperationException($"{person.SignInName} belongs to another company.");
        }

        return await services.GetRequiredService<IAccountDirectory>()
            .ProvideEmployeeAccountAsync(Company, NameOf(person), person.DisplayName, cancellationToken) is EmployeeAccountProvided provided
            ? provided.User
            : throw new InvalidOperationException($"The demo account {person.SignInName} could not be provided.");
    }

    private static async Task<bool> RestoreEmploymentAsync(IEmployeeRoster roster, EmployeeId employee, CancellationToken cancellationToken)
    {
        var current = await roster.FindAsync(Company, employee, cancellationToken)
            ?? throw new InvalidOperationException("A demo employee disappeared.");
        if (current.Status != EmployeeStatus.Active)
        {
            await roster.ReactivateAsync(Company, employee, Entry("demo.employee-restored", AuditActors.Employee(employee), new { Restored = "active" }), cancellationToken);
        }

        if (current.Team != DemoCredentials.TeamId)
        {
            await roster.ChangeTeamAsync(
                Company,
                employee,
                DemoCredentials.TeamId,
                Entry("demo.employee-restored", AuditActors.Employee(employee), new { Restored = "team" }),
                cancellationToken);
        }

        return true;
    }

    private async Task EnsureManagersAsync(EmployeeId manager, EmployeeId employee, CancellationToken cancellationToken)
    {
        for (var attempt = 1; attempt <= MostAttempts; attempt++)
        {
            await using var scope = CompanyScope();
            var teams = scope.ServiceProvider.GetRequiredService<ITeamDirectory>();
            var accounts = scope.ServiceProvider.GetRequiredService<IAccountDirectory>();
            var settled = await accounts.UnderCompanyLockAsync(
                Company,
                async token =>
                {
                    foreach (var team in await teams.ListAsync(Company, token))
                    {
                        var wanted = team.Managers.Where(candidate => candidate != employee).ToList();
                        if (team.Id == DemoCredentials.TeamId && !wanted.Contains(manager))
                        {
                            wanted.Add(manager);
                        }

                        if (wanted.Count == team.Managers.Count && wanted.TrueForAll(team.Managers.Contains))
                        {
                            continue;
                        }

                        var change = await teams.ReplaceManagersAsync(
                            Company,
                            team.Id,
                            wanted,
                            team.Version,
                            before => Entry("demo.managers-restored", AuditActors.Team(team.Id), new { Before = before.Select(id => id.Value), After = wanted.Select(id => id.Value) }),
                            token);
                        if (change.Result is not TeamAnswered)
                        {
                            return false;
                        }
                    }

                    await accounts.SyncManagerRolesAsync(Company, await teams.CompanyManagersAsync(Company, token), CancellationToken.None);
                    return true;
                },
                cancellationToken);
            if (settled)
            {
                return;
            }
        }

        throw new InvalidOperationException("The demo team's managers kept changing while they were repaired.");
    }

    private async Task RepairAsync(DemoUser person, CancellationToken cancellationToken)
    {
        var repaired = new List<string>();
        for (var attempt = 1; attempt <= MostAttempts; attempt++)
        {
            if (await TryRepairAsync(person, repaired, cancellationToken) is not { } user)
            {
                continue;
            }

            if (repaired.Count > 0)
            {
                await AuditRepairAsync(person, new Repair(user, repaired));
            }

            return;
        }

        throw new InvalidOperationException($"{person.SignInName} kept changing while it was repaired.");
    }

    private async Task<UserId?> TryRepairAsync(DemoUser person, List<string> repaired, CancellationToken cancellationToken)
    {
        var isOperator = person == DemoCredentials.Operator;
        await using var scope = isOperator ? scopes.CreateAsyncScope() : CompanyScope();
        var account = new AccountRepair(person, isOperator, scope.ServiceProvider);
        var user = await account.FreshAsync();
        if (!user.IsActive)
        {
            await (isOperator ? SetOperatorActiveAsync(active: true, cancellationToken) : SetActiveAsync(account.Accounts, IdOf(user), active: true, cancellationToken));
            Note(repaired, "active");
        }

        if (!Verifies(account.Users, user, person.Password))
        {
            await ReplacePasswordAsync(account, cancellationToken);
            Note(repaired, "password");
        }

        user = await account.FreshAsync();
        if (user.LockoutEnd > clock.GetUtcNow())
        {
            if (!(await account.Users.SetLockoutEndDateAsync(user, null)).Succeeded || !(await account.Users.ResetAccessFailedCountAsync(user)).Succeeded)
            {
                return null;
            }

            Note(repaired, "lockout");
        }

        return await RepairFactorsAsync(account, repaired, cancellationToken) ? IdOf(user) : null;
    }

    private static async Task<bool> RepairFactorsAsync(AccountRepair account, List<string> repaired, CancellationToken cancellationToken)
    {
        var user = await account.FreshAsync();
        var extras = await account.Db.UserPasskeys.CountAsync(passkey => passkey.UserId == user.Id, cancellationToken)
            + await account.Db.UserTokens.Where(token => token.UserId == user.Id).CountAsync(RecoveryCodes, cancellationToken);
        if (account.Person.AuthenticatorKey is not { } key)
        {
            if (user.TwoFactorEnabled || extras > 0)
            {
                await account.Accounts.UnderCompanyLockAsync(
                    Company,
                    token => account.Accounts.ResetSecondFactorAsync(Company, IdOf(user), token),
                    cancellationToken);
                Note(repaired, "second-factor");
            }

            return true;
        }

        var keyMatches = user.TwoFactorEnabled && string.Equals(await account.Users.GetAuthenticatorKeyAsync(user), key, StringComparison.Ordinal);
        if (keyMatches && extras == 0 && !repaired.Contains("extra-factors", StringComparer.Ordinal))
        {
            return true;
        }

        if (extras > 0)
        {
            await RemoveExtraFactorsAsync(account, user.Id, cancellationToken);
            user = await account.FreshAsync();
            Note(repaired, "extra-factors");
        }

        if (!keyMatches)
        {
            await account.KeyStore.SetAuthenticatorKeyAsync(user, key, cancellationToken);
            user.TwoFactorEnabled = true;
            Note(repaired, "authenticator");
        }

        if (!(await account.Users.UpdateSecurityStampAsync(user)).Succeeded)
        {
            return false;
        }

        await account.Db.AuthSessions.Where(session => session.UserId == user.Id).ExecuteDeleteAsync(cancellationToken);
        return true;
    }

    private static Task<bool> RemoveExtraFactorsAsync(AccountRepair account, Guid user, CancellationToken cancellationToken)
    {
        async Task<bool> RemoveAsync(CancellationToken token)
        {
            await account.Db.UserPasskeys.Where(passkey => passkey.UserId == user).ExecuteDeleteAsync(token);
            await account.Db.UserTokens.Where(candidate => candidate.UserId == user).Where(RecoveryCodes).ExecuteDeleteAsync(token);
            return true;
        }

        return account.IsOperator ? RemoveAsync(cancellationToken) : account.Accounts.UnderCompanyLockAsync(Company, RemoveAsync, cancellationToken);
    }

    private static readonly Expression<Func<IdentityUserToken<Guid>, bool>> RecoveryCodes = token =>
        token.LoginProvider == AttendanceUserStore.IdentityTokenProvider && token.Name == AttendanceUserStore.RecoveryCodesToken;

    private static void Note(List<string> repaired, string what)
    {
        if (!repaired.Contains(what, StringComparer.Ordinal))
        {
            repaired.Add(what);
        }
    }

    private static async Task ReplacePasswordAsync(AccountRepair account, CancellationToken cancellationToken)
    {
        var user = await account.FreshAsync();
        IssuedActivationCode code;
        if (account.IsOperator)
        {
            await account.Db.Users
                .Where(candidate => candidate.Id == user.Id)
                .ExecuteUpdateAsync(
                    set => set
                        .SetProperty(candidate => candidate.LockoutEnd, (DateTimeOffset?)null)
                        .SetProperty(candidate => candidate.AccessFailedCount, 0)
                        .SetProperty(candidate => candidate.ConcurrencyStamp, Guid.NewGuid().ToString()),
                    cancellationToken);
            code = await account.Codes.IssueAsync(await account.FreshAsync(), cancellationToken);
        }
        else
        {
            code = (await account.Accounts.UnderCompanyLockAsync(
                    Company,
                    token => account.Accounts.ResetPasswordAsync(Company, IdOf(user), token),
                    cancellationToken))?.ActivationCode
                ?? throw new InvalidOperationException($"The password of {account.Person.SignInName} could not be reset.");
        }

        account.Db.ChangeTracker.Clear();
        var result = await account.Codes.RedeemAsync(account.Person.SignInName, code.Code, account.Person.Password, cancellationToken);
        if (result is not AccountActivated)
        {
            throw new InvalidOperationException($"The demo password of {account.Person.SignInName} was not accepted: {result}.");
        }
    }

    private async Task<bool> SetOperatorActiveAsync(bool active, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountsDbContext>();
        var name = DemoCredentials.Operator.SignInName;
        var changed = await db.Users
            .Where(user => user.UserName == name && user.TenantId == null && user.IsActive != active)
            .ExecuteUpdateAsync(
                set => set.SetProperty(user => user.IsActive, active).SetProperty(user => user.ConcurrencyStamp, Guid.NewGuid().ToString()),
                cancellationToken) > 0;
        if (changed && !active)
        {
            await db.AuthSessions.Where(session => db.Users.Any(user => user.Id == session.UserId && user.UserName == name)).ExecuteDeleteAsync(cancellationToken);
        }

        return changed;
    }

    private static Task<bool> SetActiveAsync(IAccountDirectory accounts, UserId user, bool active, CancellationToken cancellationToken) =>
        accounts.UnderCompanyLockAsync(
            Company,
            async token =>
            {
                await accounts.SetActiveAsync(Company, user, active, token);
                return true;
            },
            cancellationToken);

    private Task AuditRepairAsync(DemoUser person, Repair repair)
    {
        LogRepaired(person.SignInName, repair.Repaired);
        var entry = Entry("demo.account-restored", AuditActors.Account(repair.User), new { person.SignInName, repair.Repaired });
        return person == DemoCredentials.Operator
            ? audit.WritePlatformAsync(entry, CancellationToken.None)
            : audit.WriteAsync(Company, entry, CancellationToken.None);
    }

    private static bool Verifies(UserManager<AttendanceUser> users, AttendanceUser user, string password) =>
        user.PasswordHash is { } hash && users.PasswordHasher.VerifyHashedPassword(user, hash, password) != PasswordVerificationResult.Failed;

    private static UserId IdOf(AttendanceUser user) => new(user.Id);

    private static SignInName NameOf(DemoUser person) =>
        SignInName.TryParse(person.SignInName, out var name)
            ? name
            : throw new InvalidOperationException($"{person.SignInName} is not a sign-in name.");

    private static AuditEntry Entry(string action, string entity, object data) => new(Actor, action, entity, JsonSerializer.Serialize(data));

    private AsyncServiceScope CompanyScope()
    {
        var scope = scopes.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Set(Company);
        return scope;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Demo company {Code} created")]
    private partial void LogCompanyCreated(string code);

    [LoggerMessage(Level = LogLevel.Information, Message = "Demo account {SignInName} set to its documented state: {Repaired}")]
    private partial void LogRepaired(string signInName, IReadOnlyList<string> repaired);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Demo accounts switched off: {Retired}")]
    private partial void LogRetired(IReadOnlyList<string> retired);

    private sealed record Repair(UserId User, IReadOnlyList<string> Repaired);

    private sealed class AccountRepair(DemoUser person, bool isOperator, IServiceProvider services)
    {
        public DemoUser Person { get; } = person;

        public bool IsOperator { get; } = isOperator;

        public UserManager<AttendanceUser> Users { get; } = services.GetRequiredService<UserManager<AttendanceUser>>();

        public IAccountDirectory Accounts { get; } = services.GetRequiredService<IAccountDirectory>();

        public ActivationCodeService Codes { get; } = services.GetRequiredService<ActivationCodeService>();

        public AccountsDbContext Db { get; } = services.GetRequiredService<AccountsDbContext>();

        public IUserAuthenticatorKeyStore<AttendanceUser> KeyStore { get; } =
            (IUserAuthenticatorKeyStore<AttendanceUser>)services.GetRequiredService<IUserStore<AttendanceUser>>();

        public async Task<AttendanceUser> FreshAsync()
        {
            Db.ChangeTracker.Clear();
            return await Users.FindByNameAsync(Person.SignInName)
                ?? throw new InvalidOperationException($"The demo account {Person.SignInName} disappeared.");
        }
    }
}
