using System.Text.Json;
using Attendance.Application.Accounts;
using Attendance.Application.Audit;
using Attendance.Application.Companies;
using Attendance.Application.Messaging;
using Attendance.Domain.Accounts;

namespace Attendance.Application.Platform.AddCompanyAdmin;

public sealed class AddCompanyAdminHandler(ICompanyRegistry companies, IAccountDirectory accounts, IAuditLog audit)
    : ICommandHandler<AddCompanyAdminCommand, PlatformResult>
{
    public const int MaxDisplayNameLength = 200;

    public async Task<PlatformResult> HandleAsync(AddCompanyAdminCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var displayName = command.DisplayName?.Trim();
        if (string.IsNullOrEmpty(displayName) || displayName.Length > MaxDisplayNameLength)
        {
            return new PlatformRequestRejected("displayName");
        }

        if (await companies.FindAsync(command.Company, cancellationToken) is not { } record)
        {
            return new CompanyNotFound();
        }

        if (!SignInName.TryCreate(command.LocalName, record.Company.Code, out var signInName))
        {
            return new PlatformRequestRejected("localName");
        }

        var invitation = await accounts.InviteCompanyAdminAsync(
            command.Company,
            signInName,
            displayName,
            invited => Describe(command, signInName, invited),
            cancellationToken);
        return invitation switch
        {
            ActiveAdminExists => new CompanyHasAdmin(),
            AdminNameInUse => new SignInNameTaken(),
            AdminInvited invited => await InvitedAsync(command, signInName, invited, cancellationToken),
        };
    }

    private async Task<PlatformResult> InvitedAsync(
        AddCompanyAdminCommand command,
        SignInName signInName,
        AdminInvited invited,
        CancellationToken cancellationToken)
    {
        await audit.WriteAsync(command.Company, Describe(command, signInName, invited), cancellationToken);
        return new CompanyAdminAdded(invited.UserId, signInName.ToString(), invited.ActivationCode);
    }

    private static AuditEntry Describe(AddCompanyAdminCommand command, SignInName signInName, AdminInvited invited) => new(
        AuditActors.Operator(command.Operator),
        "company.admin-added",
        AuditActors.Account(invited.UserId),
        JsonSerializer.Serialize(new
        {
            Company = command.Company.Value,
            SignInName = signInName.ToString(),
            invited.ActivationCode.ExpiresAt,
            CancelledInvitations = invited.Cancelled,
        }));
}
