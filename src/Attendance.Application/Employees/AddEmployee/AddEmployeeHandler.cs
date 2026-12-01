using Attendance.Application.Accounts;
using Attendance.Application.Audit;
using Attendance.Application.Companies;
using Attendance.Application.Identity;
using Attendance.Application.Messaging;
using Attendance.Application.Teams;
using Attendance.Domain.Accounts;
using Attendance.Domain.Employees;
using Attendance.Domain.Identity;

namespace Attendance.Application.Employees.AddEmployee;

public sealed class AddEmployeeHandler(
    ICompanyRegistry companies,
    IAccountDirectory accounts,
    IEmployeeRoster roster,
    IAuditLog audit,
    IIdGenerator ids,
    ITeamDirectory teams)
    : ICommandHandler<AddEmployeeCommand, AddEmployeeResult>
{
    public const int LongestPersonnelNumber = 50;
    public const int LongestDisplayName = EmployeeNames.LongestDisplayName;

    public async Task<AddEmployeeResult> HandleAsync(AddEmployeeCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var personnelNumber = command.PersonnelNumber?.Trim();
        if (string.IsNullOrEmpty(personnelNumber) || personnelNumber.Length > LongestPersonnelNumber)
        {
            return new EmployeeRejected("personnelNumber");
        }

        if (EmployeeNames.Clean(command.DisplayName) is not { } displayName)
        {
            return new EmployeeRejected("displayName");
        }

        if (await companies.FindAsync(command.Company, cancellationToken) is not { } record)
        {
            return new EmployeeCompanyMissing();
        }

        if (!record.Company.IsActive)
        {
            return new EmployeeCompanyInactive();
        }

        if (!SignInName.TryCreate(command.LocalName?.Trim(), record.Company.Code, out var signInName))
        {
            return new EmployeeRejected("localName");
        }

        if (command.TeamId is { } team && (team == Guid.Empty || !await teams.ExistsAsync(command.Company, new TeamId(team), cancellationToken)))
        {
            return new EmployeeTeamMissing();
        }

        var request = new EmployeeRequest(command, personnelNumber, displayName, signInName);
        var existing = await accounts.FindAsync(signInName, cancellationToken);
        if (await roster.FindByPersonnelNumberAsync(command.Company, personnelNumber, cancellationToken) is { } holder)
        {
            return existing == holder.User
                ? await ReissueAsync(request, holder, cancellationToken)
                : new EmployeePersonnelNumberTaken();
        }

        if (existing is { } user && await roster.IsEmployedAsync(command.Company, user, cancellationToken))
        {
            return new EmployeeSignInNameTaken();
        }

        return await AddAsync(request, cancellationToken);
    }

    private async Task<AddEmployeeResult> AddAsync(EmployeeRequest request, CancellationToken cancellationToken)
    {
        var company = request.Command.Company;
        if (await accounts.ProvideEmployeeAccountAsync(company, request.SignInName, request.DisplayName, cancellationToken) is not EmployeeAccountProvided account)
        {
            return new EmployeeSignInNameTaken();
        }

        var employee = new Employee(new EmployeeId(ids.NewId()), company, account.User, request.PersonnelNumber);
        employee.AssignTo(request.Command.TeamId is { } team ? new TeamId(team) : null);
        var saved = await roster.AddAsync(employee, Entry(request, employee.Id, "employee.added", account.Renewed), cancellationToken);
        if (saved is not EmployeeSaved)
        {
            return saved is PersonnelNumberConflict ? new EmployeePersonnelNumberTaken() : new EmployeeSignInNameTaken();
        }

        return await accounts.IssuePendingEmployeeCodeAsync(company, account.User, cancellationToken) is EmployeeCodeIssued issued
            ? new EmployeeAdded(employee.Id, request.PersonnelNumber, request.DisplayName, request.SignInName.ToString(), issued.ActivationCode)
            : new EmployeeSignInNameTaken();
    }

    private async Task<AddEmployeeResult> ReissueAsync(EmployeeRequest request, EmployeeLink holder, CancellationToken cancellationToken)
    {
        if (await accounts.IssuePendingEmployeeCodeAsync(request.Command.Company, holder.User, cancellationToken) is not EmployeeCodeIssued issued)
        {
            return new EmployeePersonnelNumberTaken();
        }

        var entry = Entry(request, holder.Employee, "employee.code-reissued", renewed: true);
        if (request.Command.TeamId is { } team && holder.Team != new TeamId(team))
        {
            await accounts.UnderCompanyLockAsync(
                request.Command.Company,
                async token =>
                {
                    await roster.ChangeTeamAsync(request.Command.Company, holder.Employee, new TeamId(team), entry, token);
                    return true;
                },
                CancellationToken.None);
        }
        else
        {
            await audit.WriteAsync(request.Command.Company, entry, CancellationToken.None);
        }
        return new EmployeeAdded(holder.Employee, request.PersonnelNumber, request.DisplayName, request.SignInName.ToString(), issued.ActivationCode);
    }

    private static AuditEntry Entry(EmployeeRequest request, EmployeeId employee, string action, bool renewed) =>
        EmployeeAudit.Entry(
            request.Command.Admin,
            action,
            employee,
            new
            {
                request.PersonnelNumber,
                SignInName = request.SignInName.ToString(),
                request.DisplayName,
                request.Command.TeamId,
                Renewed = renewed,
            });

    private sealed record EmployeeRequest(AddEmployeeCommand Command, string PersonnelNumber, string DisplayName, SignInName SignInName);
}
