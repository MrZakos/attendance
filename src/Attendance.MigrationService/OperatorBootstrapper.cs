using Attendance.Application.Accounts;
using Attendance.Domain.Accounts;
using Attendance.Infrastructure.Accounts;
using Attendance.Infrastructure.Demo;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace Attendance.MigrationService;

internal sealed partial class OperatorBootstrapper(
    UserManager<AttendanceUser> users,
    IAccountDirectory accounts,
    ActivationCodeService codes,
    IOptions<OperatorOptions> options,
    ILogger<OperatorBootstrapper> logger)
{
    private const string DisplayName = "Platform operator";
    private readonly ILogger<OperatorBootstrapper> _logger = logger;

    public async Task EnsureAsync(CancellationToken cancellationToken)
    {
        var configured = options.Value;
        if (string.IsNullOrWhiteSpace(configured.SignInName) || string.IsNullOrWhiteSpace(configured.ActivationCode))
        {
            LogNotConfigured();
            return;
        }

        if (!SignInName.TryParse(configured.SignInName, out var name)
            || !string.Equals(name.CompanyCode, SignInName.PlatformCompanyCode, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"{OperatorOptions.SectionName}:SignInName must be a name at @{SignInName.PlatformCompanyCode}.");
        }

        var signInName = name.ToString();
        if (string.Equals(signInName, DemoCredentials.Operator.SignInName, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"{OperatorOptions.SectionName}:SignInName must not be the demo operator's name.");
        }

        var operators = await users.GetUsersInRoleAsync(AccountRoles.Operator);
        if (!operators.Any(candidate => !string.Equals(candidate.UserName, DemoCredentials.Operator.SignInName, StringComparison.Ordinal)))
        {
            await accounts.CreateAsync(new NewAccount(null, name, DisplayName, AccountRole.Operator), cancellationToken);
            LogCreated(signInName);
        }

        var account = await users.FindByNameAsync(signInName);
        if (account is null || account.PasswordHash is not null)
        {
            return;
        }

        if (await codes.EnsureCodeAsync(account, configured.ActivationCode, cancellationToken))
        {
            LogCodeIssued(signInName);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "No platform operator is configured; none is created")]
    private partial void LogNotConfigured();

    [LoggerMessage(Level = LogLevel.Information, Message = "Platform operator {SignInName} created")]
    private partial void LogCreated(string signInName);

    [LoggerMessage(Level = LogLevel.Information, Message = "Activation code from the configuration issued to {SignInName}")]
    private partial void LogCodeIssued(string signInName);
}
