using System.Buffers.Text;
using System.Security.Claims;
using System.Text.Json;
using Attendance.Infrastructure.Accounts;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace Attendance.Api.Auth;

public static class AuthEndpoints
{
    public const string SignInRateLimit = "sign-in";
    private const string NextSignedIn = "signed-in";
    private const string NextEnrolMfa = "enrol-mfa";
    private const string NextAuthenticator = "authenticator";
    private const string NextPasskey = "passkey";
    private const string JsonContent = "application/json";
    private const long LargestBody = 64 * 1024;

    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var auth = app.MapGroup("/auth").AddEndpointFilter<AntiforgeryFilter>().WithTags("Auth").WithMetadata(new BodySizeLimit(LargestBody));
        auth.MapGet("/antiforgery", Antiforgery).AllowAnonymous();
        auth.MapGet("/session", SessionAsync).AllowAnonymous();
        auth.MapPost("/activate", ActivateAsync).AllowAnonymous().RequireRateLimiting(SignInRateLimit);
        auth.MapPost("/sign-in", SignInAsync).AllowAnonymous().RequireRateLimiting(SignInRateLimit);
        auth.MapPost("/sign-in/authenticator", AuthenticatorAsync).AllowAnonymous().RequireRateLimiting(SignInRateLimit);
        auth.MapPost("/sign-in/recovery-code", RecoveryCodeAsync).AllowAnonymous().RequireRateLimiting(SignInRateLimit);
        auth.MapPost("/passkey/request-options", PasskeyRequestOptionsAsync).AllowAnonymous().RequireRateLimiting(SignInRateLimit);
        auth.MapPost("/sign-in/passkey", PasskeySignInAsync).AllowAnonymous().RequireRateLimiting(SignInRateLimit);
        auth.MapPost("/sign-out", SignOutAsync).RequireAuthorization(Policies.SignedIn);
        auth.MapPost("/mfa/authenticator", StartAuthenticatorAsync).RequireAuthorization(Policies.SignedIn);
        auth.MapPost("/mfa/authenticator/enable", EnableAuthenticatorAsync).RequireAuthorization(Policies.SignedIn);
        auth.MapPost("/mfa/recovery-codes", NewRecoveryCodesAsync).RequireAuthorization(Policies.SignedIn);
        auth.MapPost("/passkeys/creation-options", PasskeyCreationOptionsAsync).RequireAuthorization(Policies.SignedIn);
        auth.MapPost("/passkeys", AddPasskeyAsync).RequireAuthorization(Policies.SignedIn);
        auth.MapGet("/passkeys", ListPasskeysAsync);
        auth.MapDelete("/passkeys/{id}", RemovePasskeyAsync);
        return app;
    }

    private static Ok<AntiforgeryTokenView> Antiforgery(HttpContext http, IAntiforgery antiforgery)
    {
        var tokens = antiforgery.GetAndStoreTokens(http);
        return TypedResults.Ok(new AntiforgeryTokenView(tokens.RequestToken ?? string.Empty, tokens.HeaderName ?? AuthRegistration.AntiforgeryHeader));
    }

    private static async Task<Ok<SessionView>> SessionAsync(ClaimsPrincipal principal, UserManager<AttendanceUser> users, MfaPolicy mfa)
    {
        if (principal.Identity?.IsAuthenticated != true || await users.GetUserAsync(principal) is not { } user)
        {
            return TypedResults.Ok(SessionView.Anonymous);
        }

        return TypedResults.Ok(new SessionView(
            SignedIn: true,
            user.Id,
            user.UserName,
            user.DisplayName,
            [.. await users.GetRolesAsync(user)],
            user.TenantId,
            SessionFacts.MfaRequired(principal),
            await mfa.HasSecondFactorAsync(user),
            SessionFacts.MfaSatisfied(principal)));
    }

    private static async Task<IResult> ActivateAsync(
        ActivateRequest request,
        ActivationCodeService codes,
        UserManager<AttendanceUser> users,
        AuthAudit audit,
        CancellationToken cancellationToken)
    {
        var result = await codes.RedeemAsync(request.SignInName, request.Code, request.Password, cancellationToken);
        switch (result)
        {
            case AccountActivated activated when await users.FindByIdAsync(activated.UserId.ToString()) is { } user:
                await audit.RecordAsync(user, "auth.activated");
                return TypedResults.NoContent();
            case ActivationPasswordRejected rejected:
                return TypedResults.ValidationProblem(
                    new Dictionary<string, string[]>(StringComparer.Ordinal) { ["password"] = [.. rejected.Problems] },
                    extensions: new Dictionary<string, object?>(StringComparer.Ordinal) { [Problems.CodeExtension] = "password-rejected" });
            case ActivationRefused refused:
                await audit.RecordActivationFailureAsync(refused.User, request.SignInName);
                return Problems.ActivationCodeInvalid();
            default:
                return Problems.ActivationCodeInvalid();
        }
    }

    private static async Task<IResult> SignInAsync(SignInRequest request, AttendanceSignInManager signIn, AuthAudit audit)
    {
        var step = await signIn.PasswordStepAsync(request.SignInName, request.Password);
        await audit.RecordAsync(step, "sign-in", request.SignInName);
        return Answer(step);
    }

    private static async Task<IResult> AuthenticatorAsync(CodeRequest request, AttendanceSignInManager signIn, AuthAudit audit)
    {
        var step = await signIn.AuthenticatorStepAsync(request.Code);
        await audit.RecordAsync(step, "authenticator step", typedSignInName: null);
        return Answer(step);
    }

    private static async Task<IResult> RecoveryCodeAsync(CodeRequest request, AttendanceSignInManager signIn, AuthAudit audit)
    {
        var step = await signIn.RecoveryCodeStepAsync(request.Code);
        await audit.RecordAsync(step, "recovery-code step", typedSignInName: null);
        return Answer(step);
    }

    private static async Task<ContentHttpResult> PasskeyRequestOptionsAsync(AttendanceSignInManager signIn) =>
        TypedResults.Content(await signIn.PasskeyRequestOptionsAsync(), JsonContent);

    private static async Task<IResult> PasskeySignInAsync(PasskeyRequest request, AttendanceSignInManager signIn, AuthAudit audit)
    {
        var step = await signIn.PasskeyStepAsync(request.CredentialJson());
        await audit.RecordAsync(step, "passkey sign-in", typedSignInName: null);
        return Answer(step);
    }

    private static async Task<IResult> PasskeyCreationOptionsAsync(
        ClaimsPrincipal principal,
        UserManager<AttendanceUser> users,
        MfaPolicy mfa,
        AttendanceSignInManager signIn,
        IOptions<AuthSettings> settings,
        TimeProvider clock)
    {
        if (await users.GetUserAsync(principal) is not { } user)
        {
            return TypedResults.Unauthorized();
        }

        if (!await MayEnrolAsync(principal, user, mfa, signIn, settings.Value, clock))
        {
            return Problems.ReauthenticationRequired();
        }

        return (await users.GetPasskeysAsync(user)).Count >= PasskeyRules.MostPerPerson
            ? Problems.PasskeyLimit()
            : TypedResults.Content(await signIn.PasskeyCreationOptionsAsync(user), JsonContent);
    }

    private static async Task<IResult> AddPasskeyAsync(
        PasskeyRequest request,
        ClaimsPrincipal principal,
        UserManager<AttendanceUser> users,
        MfaPolicy mfa,
        AttendanceSignInManager signIn,
        AuthAudit audit,
        IOptions<AuthSettings> settings,
        TimeProvider clock)
    {
        if (await users.GetUserAsync(principal) is not { } user)
        {
            return TypedResults.Unauthorized();
        }

        if (!await MayEnrolAsync(principal, user, mfa, signIn, settings.Value, clock))
        {
            return Problems.ReauthenticationRequired();
        }

        if ((await users.GetPasskeysAsync(user)).Count >= PasskeyRules.MostPerPerson)
        {
            return Problems.PasskeyLimit();
        }

        if (!await signIn.AddPasskeyAsync(user, request.CredentialJson(), request.Name)
            || await users.FindByIdAsync(user.Id.ToString()) is not { } enrolled)
        {
            return Problems.PasskeyInvalid();
        }

        await signIn.RestartWithMfaAsync(enrolled, principal);
        await audit.RecordAsync(enrolled, "auth.passkey-added");
        return TypedResults.NoContent();
    }

    private static async Task<IResult> ListPasskeysAsync(ClaimsPrincipal principal, UserManager<AttendanceUser> users)
    {
        if (await users.GetUserAsync(principal) is not { } user)
        {
            return TypedResults.Unauthorized();
        }

        var passkeys = await users.GetPasskeysAsync(user);
        return TypedResults.Ok(passkeys.Select(passkey => new PasskeyView(Base64Url.EncodeToString(passkey.CredentialId), passkey.Name, passkey.CreatedAt)).ToList());
    }

    private static async Task<IResult> RemovePasskeyAsync(
        string id,
        ClaimsPrincipal principal,
        UserManager<AttendanceUser> users,
        MfaPolicy mfa,
        AttendanceSignInManager signIn,
        AuthAudit audit,
        IOptions<AuthSettings> settings,
        TimeProvider clock)
    {
        if (await users.GetUserAsync(principal) is not { } user)
        {
            return TypedResults.Unauthorized();
        }

        if (!await MayChangeFactorsAsync(principal, user, signIn, settings.Value, clock))
        {
            return Problems.ReauthenticationRequired();
        }

        if (!Base64Url.IsValid(id) || await users.GetPasskeyAsync(user, Base64Url.DecodeFromChars(id)) is null)
        {
            return TypedResults.NotFound();
        }

        if (await mfa.IsRequiredAsync(user) && !await users.GetTwoFactorEnabledAsync(user) && (await users.GetPasskeysAsync(user)).Count <= 1)
        {
            return Problems.Of(StatusCodes.Status409Conflict, "last-second-factor", "Add another passkey or an authenticator app before removing this one.");
        }

        if (!(await users.RemovePasskeyAsync(user, Base64Url.DecodeFromChars(id))).Succeeded
            || await users.FindByIdAsync(user.Id.ToString()) is not { } remaining)
        {
            return Problems.Of(StatusCodes.Status409Conflict, "passkey-not-removed", "The passkey could not be removed; try again.");
        }

        await signIn.RestartWithMfaAsync(remaining, principal);
        await audit.RecordAsync(remaining, "auth.passkey-removed");
        return TypedResults.NoContent();
    }

    private static async Task<NoContent> SignOutAsync(
        ClaimsPrincipal principal,
        AttendanceSignInManager signIn,
        UserManager<AttendanceUser> users,
        AuthAudit audit)
    {
        var user = await users.GetUserAsync(principal);
        await signIn.SignOutAsync();
        if (user is not null)
        {
            await audit.RecordAsync(user, "auth.signed-out");
        }

        return TypedResults.NoContent();
    }

    private static async Task<IResult> StartAuthenticatorAsync(
        ClaimsPrincipal principal,
        UserManager<AttendanceUser> users,
        MfaPolicy mfa,
        AuthenticatorEnrollment enrollment,
        AttendanceSignInManager signIn,
        IOptions<AuthSettings> settings,
        TimeProvider clock)
    {
        if (await users.GetUserAsync(principal) is not { } user)
        {
            return TypedResults.Unauthorized();
        }

        if (!await MayEnrolAsync(principal, user, mfa, signIn, settings.Value, clock))
        {
            return Problems.ReauthenticationRequired();
        }

        var pending = await enrollment.StartAsync(user);
        return TypedResults.Ok(new AuthenticatorSetupView(pending.SharedKey, pending.AuthenticatorUri));
    }

    private static async Task<IResult> EnableAuthenticatorAsync(
        CodeRequest request,
        ClaimsPrincipal principal,
        UserManager<AttendanceUser> users,
        MfaPolicy mfa,
        AuthenticatorEnrollment enrollment,
        AttendanceSignInManager signIn,
        AuthAudit audit,
        IOptions<AuthSettings> settings,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        if (await users.GetUserAsync(principal) is not { } user)
        {
            return TypedResults.Unauthorized();
        }

        if (!await MayEnrolAsync(principal, user, mfa, signIn, settings.Value, clock))
        {
            return Problems.ReauthenticationRequired();
        }

        var recoveryCodes = await enrollment.CompleteAsync(user.Id, request.Code, cancellationToken);
        if (recoveryCodes is null || await users.FindByIdAsync(user.Id.ToString()) is not { } enrolled)
        {
            return Problems.SecondFactorInvalid();
        }

        await signIn.RestartWithMfaAsync(enrolled, principal);
        await audit.RecordAsync(enrolled, "auth.authenticator-enabled");
        return TypedResults.Ok(new RecoveryCodesView(recoveryCodes));
    }

    private static async Task<IResult> NewRecoveryCodesAsync(
        ClaimsPrincipal principal,
        UserManager<AttendanceUser> users,
        AttendanceSignInManager signIn,
        AuthAudit audit,
        IOptions<AuthSettings> settings,
        TimeProvider clock)
    {
        if (await users.GetUserAsync(principal) is not { } user)
        {
            return TypedResults.Unauthorized();
        }

        if (!await MayChangeFactorsAsync(principal, user, signIn, settings.Value, clock))
        {
            return Problems.ReauthenticationRequired();
        }

        if (!await users.GetTwoFactorEnabledAsync(user))
        {
            return Problems.Of(StatusCodes.Status409Conflict, "authenticator-not-enabled", "Recovery codes need an authenticator app first.");
        }

        var codes = await users.GenerateNewTwoFactorRecoveryCodesAsync(user, AuthenticatorEnrollment.RecoveryCodeCount) ?? [];
        await audit.RecordAsync(user, "auth.recovery-codes-renewed");
        return TypedResults.Ok(new RecoveryCodesView([.. codes]));
    }

    private static async Task<bool> MayEnrolAsync(
        ClaimsPrincipal principal,
        AttendanceUser user,
        MfaPolicy mfa,
        AttendanceSignInManager signIn,
        AuthSettings settings,
        TimeProvider clock) =>
        SessionFacts.SignedInWithin(principal, settings.FreshSignInWindow, clock.GetUtcNow())
        && await IsCurrentAsync(principal, user, signIn)
        && (SessionFacts.MfaPerformed(principal) || !await mfa.HasSecondFactorAsync(user));

    private static async Task<bool> MayChangeFactorsAsync(
        ClaimsPrincipal principal,
        AttendanceUser user,
        AttendanceSignInManager signIn,
        AuthSettings settings,
        TimeProvider clock) =>
        SessionFacts.MfaPerformed(principal)
        && SessionFacts.SignedInWithin(principal, settings.FreshSignInWindow, clock.GetUtcNow())
        && await IsCurrentAsync(principal, user, signIn);

    private static Task<bool> IsCurrentAsync(ClaimsPrincipal principal, AttendanceUser user, AttendanceSignInManager signIn) =>
        signIn.ValidateSecurityStampAsync(user, principal.FindFirstValue(signIn.Options.ClaimsIdentity.SecurityStampClaimType));

    private static IResult Answer(SignInStep step) => step switch
    {
        SignedIn signedIn => TypedResults.Ok(new SignInView(signedIn.SecondFactorPending ? NextEnrolMfa : NextSignedIn)),
        AuthenticatorCodeNeeded => TypedResults.Ok(new SignInView(NextAuthenticator)),
        PasskeyNeeded => TypedResults.Ok(new SignInView(NextPasskey)),
        AccountInactive => Problems.AccountInactive(),
        CompanySuspended => Problems.CompanySuspended(),
        CredentialsRejected => Problems.InvalidCredentials(),
    };

    internal sealed record AntiforgeryTokenView(string Token, string HeaderName);

    internal sealed record ActivateRequest(string? SignInName, string? Code, string? Password);

    internal sealed record SignInRequest(string? SignInName, string? Password);

    internal sealed record CodeRequest(string? Code);

    internal sealed record PasskeyRequest(JsonElement Credential, string? Name)
    {
        public string? CredentialJson() => Credential.ValueKind == JsonValueKind.Object ? Credential.GetRawText() : null;
    }

    internal sealed record PasskeyView(string Id, string? Name, DateTimeOffset CreatedAt);

    internal sealed record SignInView(string Next);

    internal sealed record AuthenticatorSetupView(string SharedKey, string AuthenticatorUri);

    internal sealed record RecoveryCodesView(IReadOnlyList<string> RecoveryCodes);

    internal sealed record SessionView(
        bool SignedIn,
        Guid? UserId,
        string? SignInName,
        string? DisplayName,
        IReadOnlyList<string> Roles,
        Guid? Company,
        bool MfaRequired,
        bool MfaEnrolled,
        bool MfaSatisfied)
    {
        public static SessionView Anonymous { get; } = new(false, null, null, null, [], null, false, false, false);
    }
}
