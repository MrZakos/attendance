using Attendance.Application.Companies;
using Attendance.Domain.Identity;
using Attendance.Infrastructure.Accounts;
using Attendance.Infrastructure.Demo;
using Microsoft.AspNetCore.Identity;

namespace Attendance.Api.Auth;

public sealed class MfaPolicy(UserManager<AttendanceUser> users, ICompanyRegistry companies)
{
    public static bool IsRequired(IEnumerable<string> roles, bool companyRequiresEmployeeMfa)
    {
        ArgumentNullException.ThrowIfNull(roles);

        var held = roles.ToList();
        return held.Exists(AccountRoles.RequiringMfa.Contains)
            || (companyRequiresEmployeeMfa && held.Contains(AccountRoles.Employee, StringComparer.Ordinal));
    }

    public async Task<bool> IsRequiredAsync(AttendanceUser user)
    {
        ArgumentNullException.ThrowIfNull(user);

        if (DemoCredentials.IsDemoAccount(user))
        {
            return false;
        }

        var roles = await users.GetRolesAsync(user);
        var companyRule = user.TenantId is { } company
            && (await companies.FindAsync(new TenantId(company), CancellationToken.None))?.Company.Settings.RequireEmployeeMfa == true;
        return IsRequired(roles, companyRule);
    }

    public async Task<bool> CompanyAllowsSignInAsync(AttendanceUser user)
    {
        ArgumentNullException.ThrowIfNull(user);

        return user.TenantId is not { } company
            || (await companies.FindAsync(new TenantId(company), CancellationToken.None))?.Company.IsActive == true;
    }

    public async Task<bool> HasSecondFactorAsync(AttendanceUser user) =>
        await users.GetTwoFactorEnabledAsync(user) || (await users.GetPasskeysAsync(user)).Count > 0;
}
