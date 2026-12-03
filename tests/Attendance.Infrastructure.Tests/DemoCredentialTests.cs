using Attendance.Infrastructure.Accounts;
using Attendance.Infrastructure.Demo;

namespace Attendance.Infrastructure.Tests;

public sealed class DemoCredentialTests
{
    [Fact]
    public async Task EachDemoPasswordPassesThePasswordRulesForItsOwnName()
    {
        foreach (var person in DemoCredentials.All)
        {
            person.Password.Length.ShouldBeGreaterThanOrEqualTo(AccountsRegistration.MinimumPasswordLength, person.SignInName);
            var result = await new CommonPasswordValidator().ValidateAsync(null!, new AttendanceUser { UserName = person.SignInName }, person.Password);
            result.Succeeded.ShouldBeTrue(person.SignInName);
        }
    }

    [Fact]
    public void OnlyTheFourDemoAccountsInTheirOwnPlacesAreDemoAccounts()
    {
        var company = DemoCredentials.CompanyId.Value;
        var elsewhere = Guid.Parse("44454d4f-0000-4000-8000-0000000000ff");

        DemoCredentials.IsDemoAccount(new AttendanceUser { UserName = "demo@platform", TenantId = null }).ShouldBeTrue();
        foreach (var name in new[] { "admin@demo", "manager@demo", "employee@demo" })
        {
            DemoCredentials.IsDemoAccount(new AttendanceUser { UserName = name, TenantId = company }).ShouldBeTrue(name);
            DemoCredentials.IsDemoAccount(new AttendanceUser { UserName = name, TenantId = elsewhere }).ShouldBeFalse(name);
            DemoCredentials.IsDemoAccount(new AttendanceUser { UserName = name, TenantId = null }).ShouldBeFalse(name);
        }

        DemoCredentials.IsDemoAccount(new AttendanceUser { UserName = "demo@platform", TenantId = company }).ShouldBeFalse();
        DemoCredentials.IsDemoAccount(new AttendanceUser { UserName = "visitor@demo", TenantId = company }).ShouldBeFalse();
        DemoCredentials.IsDemoAccount(new AttendanceUser { UserName = "Admin@demo", TenantId = company }).ShouldBeFalse();
        DemoCredentials.IsDemoAccount(new AttendanceUser { UserName = "operator@platform", TenantId = null }).ShouldBeFalse();
    }
}
