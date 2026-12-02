using Attendance.Infrastructure.Accounts;
using Microsoft.AspNetCore.Authorization;

namespace Attendance.Api.Auth;

public static class Policies
{
    public const string SignedIn = "signed-in";
    public const string CompanyMember = "company-member";
    public const string CompanyAdmin = "company-admin";
    public const string Manager = "manager";
    public const string Operator = "operator";

    public static AuthorizationPolicy FullSession { get; } = new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .AddRequirements(new MfaSatisfiedRequirement())
        .Build();

    public static void Configure(AuthorizationBuilder authorization)
    {
        ArgumentNullException.ThrowIfNull(authorization);

        authorization
            .SetDefaultPolicy(FullSession)
            .SetFallbackPolicy(FullSession)
            .AddPolicy(SignedIn, policy => policy.RequireAuthenticatedUser())
            .AddPolicy(CompanyMember, policy => policy.Combine(FullSession).RequireClaim(AuthClaims.Tenant))
            .AddPolicy(CompanyAdmin, policy => policy.Combine(FullSession).RequireClaim(AuthClaims.Tenant).RequireRole(AccountRoles.CompanyAdmin))
            .AddPolicy(Manager, policy => policy.Combine(FullSession).RequireClaim(AuthClaims.Tenant).RequireRole(AccountRoles.Manager, AccountRoles.CompanyAdmin))
            .AddPolicy(Operator, policy => policy
                .Combine(FullSession)
                .RequireRole(AccountRoles.Operator)
                .RequireAssertion(context => SessionFacts.Company(context.User) is null));
    }
}
