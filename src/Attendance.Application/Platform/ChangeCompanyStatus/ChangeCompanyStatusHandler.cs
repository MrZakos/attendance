using System.Text.Json;
using Attendance.Application.Audit;
using Attendance.Application.Companies;
using Attendance.Application.Messaging;
using Attendance.Domain.Tenants;

namespace Attendance.Application.Platform.ChangeCompanyStatus;

public sealed class ChangeCompanyStatusHandler(ICompanyRegistry companies, IAuditLog audit)
    : ICommandHandler<ChangeCompanyStatusCommand, PlatformResult>
{
    public async Task<PlatformResult> HandleAsync(ChangeCompanyStatusCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var entry = new AuditEntry(
            AuditActors.Operator(command.Operator),
            command.Status == TenantStatus.Suspended ? "company.suspended" : "company.resumed",
            AuditActors.Company(command.Company),
            JsonSerializer.Serialize(new { Status = command.Status.ToString() }));
        var change = await companies.ChangeAsync(command.Company, expectedVersion: null, company =>
        {
            if (command.Status == TenantStatus.Suspended)
            {
                company.Suspend();
            }
            else
            {
                company.Resume();
            }

            return entry;
        }, cancellationToken);

        if (change is not CompanyChangeSaved)
        {
            return new CompanyNotFound();
        }

        await audit.WritePlatformAsync(entry, CancellationToken.None);
        return new CompanyStatusChanged(command.Status);
    }
}
