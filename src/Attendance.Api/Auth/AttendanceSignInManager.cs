using System.Globalization;
using System.Security.Claims;
using Attendance.Domain.Accounts;
using Attendance.Infrastructure.Accounts;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace Attendance.Api.Auth;

public sealed class AttendanceSignInManager(
    UserManager<AttendanceUser> users,
    IHttpContextAccessor contextAccessor,
    IUserClaimsPrincipalFactory<AttendanceUser> claimsFactory,
    IOptions<IdentityOptions> options,
    ILogger<SignInManager<AttendanceUser>> logger,
    IAuthenticationSchemeProvider schemes,
    IUserConfirmation<AttendanceUser> confirmation,
    MfaPolicy mfa,
    SessionStarter sessions,
    TimeProvider clock)
    : SignInManager<AttendanceUser>(users, contextAccessor, claimsFactory, options, logger, schemes, confirmation)
{
    private static readonly Lazy<string> DummyPasswordHash = new(() =>
        new PasswordHasher<AttendanceUser>(Microsoft.Extensions.Options.Options.Create(new PasswordHasherOptions { IterationCount = AccountsRegistration.PasswordHashIterations }))
            .HashPassword(new AttendanceUser(), Guid.NewGuid().ToString("N")));

    public override async Task<bool> CanSignInAsync(AttendanceUser user)
    {
        ArgumentNullException.ThrowIfNull(user);

        return await base.CanSignInAsync(user) && user.IsActive && await mfa.CompanyAllowsSignInAsync(user);
    }

    public override async Task<bool> ValidateSecurityStampAsync(AttendanceUser? user, string? securityStamp) =>
        user is not null && await base.ValidateSecurityStampAsync(user, securityStamp) && await CanSignInAsync(user);

    public override async Task SignInWithClaimsAsync(AttendanceUser user, AuthenticationProperties? authenticationProperties, IEnumerable<Claim> additionalClaims)
    {
        ArgumentNullException.ThrowIfNull(additionalClaims);

        var principal = await CreateUserPrincipalAsync(user);
        var identity = principal.Identities.First();
        identity.AddClaims(additionalClaims);
        if (!identity.HasClaim(claim => string.Equals(claim.Type, AuthClaims.AuthenticatedAt, StringComparison.Ordinal)))
        {
            identity.AddClaim(new Claim(AuthClaims.AuthenticatedAt, clock.GetUtcNow().ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture)));
        }

        var properties = authenticationProperties ?? new AuthenticationProperties();
        properties.IsPersistent = true;
        await sessions.StartAsync(Context, principal, properties);
        Context.User = principal;
    }

    public async Task<SignInStep> PasswordStepAsync(string? signInName, string? password)
    {
        if (!SignInName.TryParse(signInName, out var name) || string.IsNullOrEmpty(password))
        {
            BurnPasswordCheck(password);
            return new CredentialsRejected(null);
        }

        var user = await UserManager.FindByNameAsync(name.ToString());
        if (user is null || await UserManager.IsLockedOutAsync(user))
        {
            BurnPasswordCheck(password);
            return new CredentialsRejected(user);
        }

        if (!await UserManager.CheckPasswordAsync(user, password))
        {
            await UserManager.AccessFailedAsync(user);
            return new CredentialsRejected(user);
        }

        if (!user.IsActive)
        {
            return new AccountInactive(user);
        }

        if (!await mfa.CompanyAllowsSignInAsync(user))
        {
            return new CompanySuspended(user);
        }

        if (await IsTwoFactorEnabledAsync(user))
        {
            await SignInOrTwoFactorAsync(user, isPersistent: true);
            return new AuthenticatorCodeNeeded(user);
        }

        var secondFactorRequired = await mfa.IsRequiredAsync(user);
        if (secondFactorRequired && (await UserManager.GetPasskeysAsync(user)).Count > 0)
        {
            return new PasskeyNeeded(user);
        }

        await UserManager.ResetAccessFailedCountAsync(user);
        await SignInOrTwoFactorAsync(user, isPersistent: true);
        return new SignedIn(user, secondFactorRequired);
    }

    public async Task<SignInStep> AuthenticatorStepAsync(string? code)
    {
        var user = await GetTwoFactorAuthenticationUserAsync();
        if (user is null)
        {
            return new CredentialsRejected(null);
        }

        var result = await TwoFactorAuthenticatorSignInAsync(code ?? string.Empty, isPersistent: true, rememberClient: false);
        return result.Succeeded ? new SignedIn(user, SecondFactorPending: false) : new CredentialsRejected(user);
    }

    public async Task<SignInStep> RecoveryCodeStepAsync(string? code)
    {
        var user = await GetTwoFactorAuthenticationUserAsync();
        if (user is null || await UserManager.IsLockedOutAsync(user) || !await CanSignInAsync(user))
        {
            return new CredentialsRejected(user);
        }

        var redeemed = await UserManager.RedeemTwoFactorRecoveryCodeAsync(user, code ?? string.Empty);
        if (!redeemed.Succeeded)
        {
            await UserManager.AccessFailedAsync(user);
            return new CredentialsRejected(user);
        }

        await UserManager.ResetAccessFailedCountAsync(user);
        await Context.SignOutAsync(IdentityConstants.TwoFactorUserIdScheme);
        await SignInWithClaimsAsync(user, authenticationProperties: null, [new Claim(AuthClaims.AuthenticationMethod, AuthClaims.Mfa)]);
        return new SignedIn(user, SecondFactorPending: false);
    }

    public Task UpgradeToMfaAsync(AttendanceUser user) =>
        SignInWithClaimsAsync(user, authenticationProperties: null, [new Claim(AuthClaims.AuthenticationMethod, AuthClaims.Mfa)]);

    private void BurnPasswordCheck(string? password) =>
        UserManager.PasswordHasher.VerifyHashedPassword(new AttendanceUser(), DummyPasswordHash.Value, password ?? string.Empty);
}
