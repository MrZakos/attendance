using System.Globalization;
using System.Security.Claims;
using Attendance.Api.Auth;
using Attendance.Infrastructure.Accounts;
using Attendance.Infrastructure.Demo;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace Attendance.Api.Tests;

public sealed class MfaRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(new[] { "Employee" }, false, false)]
    [InlineData(new[] { "Employee" }, true, true)]
    [InlineData(new[] { "Employee", "Manager" }, false, true)]
    [InlineData(new[] { "CompanyAdmin" }, false, true)]
    [InlineData(new[] { "Operator" }, false, true)]
    public void SecondFactorIsRequiredByRoleOrByTheCompanyRule(string[] roles, bool companyRule, bool required) =>
        MfaPolicy.IsRequired(roles, companyRule).ShouldBe(required);

    [Theory]
    [InlineData(false, false, true)]
    [InlineData(true, false, false)]
    [InlineData(true, true, true)]
    public void SessionSatisfiesMfaOnlyWithASecondFactorWhenOneIsRequired(bool required, bool performed, bool satisfied) =>
        SessionFacts.MfaSatisfied(Principal(required, performed, Now)).ShouldBe(satisfied);

    [Theory]
    [InlineData(-9, true)]
    [InlineData(-11, false)]
    [InlineData(5, false)]
    public void FreshSignInWindowCountsFromTheSignIn(int minutesFromNow, bool fresh) =>
        SessionFacts.SignedInWithin(Principal(true, true, Now.AddMinutes(minutesFromNow)), TimeSpan.FromMinutes(10), Now).ShouldBe(fresh);

    [Theory]
    [InlineData(true, true, -11)]
    [InlineData(true, false, -1)]
    [InlineData(false, false, -11)]
    public async Task ASensitiveChangeNeedsASatisfiedSignInWithinTenMinutes(bool mfaRequired, bool mfaPerformed, int minutesFromNow) =>
        (await NewFreshSignIn().AllowsAsync(Principal(mfaRequired, mfaPerformed, Now.AddMinutes(minutesFromNow)))).ShouldBeFalse();

    [Fact]
    public async Task TheFourDemoAccountsNeedNoSecondStep()
    {
        var policy = new MfaPolicy(null!, null!);
        var company = DemoCredentials.CompanyId.Value;

        (await policy.IsRequiredAsync(new AttendanceUser { UserName = DemoCredentials.Operator.SignInName })).ShouldBeFalse();
        foreach (var person in new[] { DemoCredentials.Admin, DemoCredentials.Manager, DemoCredentials.Employee })
        {
            (await policy.IsRequiredAsync(new AttendanceUser { UserName = person.SignInName, TenantId = company })).ShouldBeFalse();
        }
    }

    [Theory]
    [InlineData(true, -11)]
    [InlineData(false, -11)]
    public async Task EnrolmentNeedsASignInWithinTenMinutes(bool mfaPerformed, int minutesFromNow) =>
        (await NewFreshSignIn().AllowsEnrolmentAsync(Principal(false, mfaPerformed, Now.AddMinutes(minutesFromNow)))).ShouldBeFalse();

    [Fact]
    public async Task RequirementPassesOnlySatisfiedSessions()
    {
        var requirement = new MfaSatisfiedRequirement();
        var satisfied = new AuthorizationHandlerContext([requirement], Principal(true, true, Now), null);
        var unsatisfied = new AuthorizationHandlerContext([requirement], Principal(true, false, Now), null);

        await requirement.HandleAsync(satisfied);
        await requirement.HandleAsync(unsatisfied);

        satisfied.HasSucceeded.ShouldBeTrue();
        unsatisfied.HasSucceeded.ShouldBeFalse();
    }

    private static FreshSignIn NewFreshSignIn() => new(null!, null!, null!, Options.Create(new AuthSettings()), new FixedClock(Now));

    private static ClaimsPrincipal Principal(bool mfaRequired, bool mfaPerformed, DateTimeOffset signedInAt)
    {
        var claims = new List<Claim>
        {
            new(AuthClaims.MfaRequired, mfaRequired ? AuthClaims.True : AuthClaims.False),
            new(AuthClaims.AuthenticatedAt, signedInAt.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture)),
        };
        if (mfaPerformed)
        {
            claims.Add(new Claim(AuthClaims.AuthenticationMethod, AuthClaims.Mfa));
        }

        return new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
