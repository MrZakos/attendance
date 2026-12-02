using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Attendance.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261202102821_WorkerJobs : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateRole(DatabasePrincipals.JobsRole);
        migrationBuilder.GrantToRole(DatabasePrincipals.JobsRole, "Tenants", "SELECT");
        migrationBuilder.GrantToRole(DatabasePrincipals.JobsRole, "Employees", "SELECT ([TenantId], [Id], [Status])");
        migrationBuilder.GrantToRole(DatabasePrincipals.JobsRole, "Shifts", "SELECT");
        migrationBuilder.GrantToRole(DatabasePrincipals.JobsRole, "Shifts", "UPDATE ([Status], [Revision])");
        migrationBuilder.GrantToRole(DatabasePrincipals.JobsRole, "AuditEvents", "INSERT");
        migrationBuilder.GrantToRole(DatabasePrincipals.JobsRole, "IdempotencyKeys", "SELECT ([TenantId], [ExpiresAtUtc]), DELETE");
        migrationBuilder.AddCompaniesForJobs();
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCompaniesForJobs();
        migrationBuilder.DropRole(DatabasePrincipals.JobsRole);
    }
}
