using Attendance.Application.Accounts;
using Attendance.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Attendance.Infrastructure.Accounts;

public static class AccountsRegistration
{
    public const int MinimumPasswordLength = 12;
    public const int MaxFailedAccessAttempts = 5;
    public const int PasswordHashIterations = 210_000;
    public const string AllowedSignInNameCharacters = "abcdefghijklmnopqrstuvwxyz0123456789._-@";
    public static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);

    public static IdentityBuilder AddAccounts(this IServiceCollection services, string connectionString)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        services.AddPooledDbContextFactory<AccountsDbContext>(options =>
            options.UseAttendanceSqlServer(connectionString, AccountsDbContext.MigrationsHistoryTable));
        services.AddScoped(provider => provider.GetRequiredService<IDbContextFactory<AccountsDbContext>>().CreateDbContext());
        services.TryAddSingleton(TimeProvider.System);
        services.Configure<PasswordHasherOptions>(options => options.IterationCount = PasswordHashIterations);
        services.AddScoped<ActivationCodeService>();
        services.AddScoped<AuthenticatorEnrollment>();
        services.AddScoped<IAccountDirectory, AccountDirectory>();

        return services.AddIdentityCore<AttendanceUser>(ConfigureIdentity)
            .AddRoles<AttendanceRole>()
            .AddUserStore<AttendanceUserStore>()
            .AddRoleStore<RoleStore<AttendanceRole, AccountsDbContext, Guid>>()
            .AddTokenProvider<TotpTokenProvider>(TokenOptions.DefaultAuthenticatorProvider)
            .AddPasswordValidator<CommonPasswordValidator>();
    }

    public static void ConfigureIdentity(IdentityOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        options.Password.RequiredLength = MinimumPasswordLength;
        options.Password.RequireDigit = false;
        options.Password.RequireLowercase = false;
        options.Password.RequireUppercase = false;
        options.Password.RequireNonAlphanumeric = false;
        options.Password.RequiredUniqueChars = 1;
        options.Lockout.MaxFailedAccessAttempts = MaxFailedAccessAttempts;
        options.Lockout.DefaultLockoutTimeSpan = LockoutDuration;
        options.Lockout.AllowedForNewUsers = true;
        options.User.AllowedUserNameCharacters = AllowedSignInNameCharacters;
        options.User.RequireUniqueEmail = false;
        options.SignIn.RequireConfirmedAccount = false;
        options.SignIn.RequireConfirmedEmail = false;
        options.Tokens.AuthenticatorTokenProvider = TokenOptions.DefaultAuthenticatorProvider;
        options.Stores.SchemaVersion = IdentitySchemaVersions.Version3;
    }
}
