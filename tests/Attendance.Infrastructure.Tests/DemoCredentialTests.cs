using Attendance.Infrastructure.Accounts;
using Attendance.Infrastructure.Demo;

namespace Attendance.Infrastructure.Tests;

public sealed class DemoCredentialTests
{
    private const int AuthenticatorKeyBytes = 20;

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
    public void EveryRoleThatNeedsTwoStepsHasAKeyOfTwentyBytes()
    {
        string?[] keys = [.. DemoCredentials.All.Select(person => person.AuthenticatorKey)];

        keys.Count(key => key is null).ShouldBe(1);
        DemoCredentials.Employee.AuthenticatorKey.ShouldBeNull();
        foreach (var key in keys.OfType<string>())
        {
            Base32.Decode(key).Length.ShouldBe(AuthenticatorKeyBytes, key);
        }
    }
}
