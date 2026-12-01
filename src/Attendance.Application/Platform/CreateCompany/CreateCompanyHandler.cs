using System.Text.Json;
using Attendance.Application.Audit;
using Attendance.Application.Companies;
using Attendance.Application.Identity;
using Attendance.Application.Messaging;
using Attendance.Domain.Identity;
using Attendance.Domain.Tenants;
using NodaTime;

namespace Attendance.Application.Platform.CreateCompany;

public sealed class CreateCompanyHandler(ICompanyRegistry companies, IAuditLog audit, IIdGenerator ids)
    : ICommandHandler<CreateCompanyCommand, PlatformResult>
{
    public const string DefaultTimeZone = "Europe/Zurich";
    public const int MaxNameLength = 200;

    public async Task<PlatformResult> HandleAsync(CreateCompanyCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var name = command.Name?.Trim();
        var code = command.Code?.Trim().ToLowerInvariant();
        var timeZone = string.IsNullOrWhiteSpace(command.TimeZoneId) ? DefaultTimeZone : command.TimeZoneId.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > MaxNameLength)
        {
            return new PlatformRequestRejected("name");
        }

        if (!Tenant.IsUsableCode(code))
        {
            return new PlatformRequestRejected("code");
        }

        if (DateTimeZoneProviders.Tzdb.GetZoneOrNull(timeZone) is null)
        {
            return new PlatformRequestRejected("timeZoneId");
        }

        var company = new Tenant(new TenantId(ids.NewId()), name, code!, timeZone, TenantSettings.Default);
        var entry = new AuditEntry(
            AuditActors.Operator(command.Operator),
            "company.created",
            AuditActors.Company(company.Id),
            JsonSerializer.Serialize(new { company.Name, company.Code, company.TimeZoneId }));
        if (!await companies.TryAddAsync(company, entry, cancellationToken))
        {
            return new CompanyCodeTaken();
        }

        await audit.WritePlatformAsync(entry, CancellationToken.None);
        return new CompanyCreated(company.Id);
    }
}
