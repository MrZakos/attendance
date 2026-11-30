using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Attendance.Infrastructure.Persistence;

internal static class TenantTables
{
    public const string TenantIdColumn = "TenantId";
    public const string CompaniesTable = "Tenants";

    public static TableBuilder<TEntity> RequireTenant<TEntity>(this TableBuilder<TEntity> table)
        where TEntity : class
    {
        table.HasCheckConstraint($"CK_{table.Name}_TenantId", $"[{TenantIdColumn}] <> '00000000-0000-0000-0000-000000000000'");
        return table;
    }
}
