using System.Threading.RateLimiting;
using Attendance.Infrastructure.Accounts;
using Attendance.ServiceDefaults;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace Attendance.Api.Auth;

public static class AuthRegistration
{
    public const string ApplicationName = "Attendance";
    public const string AntiforgeryHeader = "X-XSRF-TOKEN";
    private static readonly TimeSpan TwoFactorStepLifetime = TimeSpan.FromMinutes(5);

    public static WebApplicationBuilder AddAttendanceAuth(this WebApplicationBuilder builder, IdentityBuilder identity)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(identity);

        var development = builder.Environment.IsDevelopment();
        var services = builder.Services;
        services.AddOptions<AuthSettings>()
            .Bind(builder.Configuration.GetSection(AuthSettings.SectionName))
            .Validate(settings => development || PasskeyRules.IsProductionDomain(settings.PasskeyServerDomain), "Auth:PasskeyServerDomain must be the production host name.")
            .ValidateOnStart();

        identity.AddSignInManager<AttendanceSignInManager>().AddClaimsPrincipalFactory<AttendanceClaimsFactory>();
        services.AddScoped(provider => (AttendanceSignInManager)provider.GetRequiredService<SignInManager<AttendanceUser>>());
        services.AddScoped<MfaPolicy>();
        services.AddScoped<FreshSignIn>();
        services.AddScoped<AuthAudit>();
        services.AddSingleton<SessionStarter>();

        AddSessions(services, development);
        services.AddOptions<IdentityPasskeyOptions>().Configure<IOptions<AuthSettings>>((options, settings) =>
        {
            var domain = settings.Value.PasskeyServerDomain;
            options.ServerDomain = domain;
            options.UserVerificationRequirement = PasskeyRules.Required;
            options.ResidentKeyRequirement = PasskeyRules.Required;
            options.AttestationConveyancePreference = PasskeyRules.NoAttestation;
            options.ValidateOrigin = context =>
                ValueTask.FromResult(PasskeyRules.IsAllowedOrigin(context.Origin, context.CrossOrigin, context.TopOrigin, domain, development));
        });

        Policies.Configure(services.AddAuthorizationBuilder());
        services.AddSingleton<IAuthorizationMiddlewareResultHandler, ProblemAuthorizationResultHandler>();
        services.AddAntiforgery(options =>
        {
            options.HeaderName = AntiforgeryHeader;
            AuthCookies.Harden(options.Cookie, AuthCookies.Antiforgery, development);
        });
        services.AddDataProtection()
            .SetApplicationName(ApplicationName)
            .PersistKeysToDbContext<AccountsDbContext>()
            .ProtectKeysWithKeyVault(builder.Configuration, development);
        AddSignInRateLimit(services);
        return builder;
    }

    private static void AddSessions(IServiceCollection services, bool development)
    {
        services.AddAuthentication(IdentityConstants.ApplicationScheme).AddIdentityCookies();
        services.AddSingleton<SqlTicketStore>();
        services.AddOptions<CookieAuthenticationOptions>(IdentityConstants.ApplicationScheme)
            .Configure<SqlTicketStore, IOptions<AuthSettings>>((options, store, settings) =>
            {
                AuthCookies.Harden(options.Cookie, AuthCookies.Session, development);
                options.SessionStore = store;
                options.ExpireTimeSpan = settings.Value.SessionIdleTimeout;
                options.SlidingExpiration = true;
                options.Events.OnRedirectToLogin = context => Answer(context.Response, StatusCodes.Status401Unauthorized);
                options.Events.OnRedirectToAccessDenied = context => Answer(context.Response, StatusCodes.Status403Forbidden);
            });
        services.Configure<CookieAuthenticationOptions>(IdentityConstants.TwoFactorUserIdScheme, options =>
        {
            AuthCookies.Harden(options.Cookie, AuthCookies.TwoFactor, development);
            options.ExpireTimeSpan = TwoFactorStepLifetime;
        });
        services.AddOptions<SecurityStampValidatorOptions>().Configure<IOptions<AuthSettings>>((options, settings) =>
        {
            options.ValidationInterval = settings.Value.SecurityStampInterval;
            options.OnRefreshingPrincipal = SessionClaims.CarryAcrossRefresh;
        });
    }

    private static void AddSignInRateLimit(IServiceCollection services) =>
        services.AddRateLimiter(options =>
        {
            options.AddPolicy(AuthEndpoints.SignInRateLimit, context => RateLimitPartition.GetFixedWindowLimiter(
                ClientAddress.PartitionKey(context.Connection.RemoteIpAddress),
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = context.RequestServices.GetRequiredService<IOptions<AuthSettings>>().Value.SignInAttemptsPerMinute,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                }));
        });

    private static Task Answer(HttpResponse response, int status)
    {
        response.StatusCode = status;
        return Task.CompletedTask;
    }
}
