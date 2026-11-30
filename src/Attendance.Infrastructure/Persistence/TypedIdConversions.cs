using Attendance.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Attendance.Infrastructure.Persistence;

internal static class TypedIdConversions
{
    public static ModelConfigurationBuilder AddTypedIdConversions(this ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<TenantId>().HaveConversion<TenantIdConverter>();
        configurationBuilder.Properties<EmployeeId>().HaveConversion<EmployeeIdConverter>();
        configurationBuilder.Properties<ShiftId>().HaveConversion<ShiftIdConverter>();
        configurationBuilder.Properties<ClockEventId>().HaveConversion<ClockEventIdConverter>();
        configurationBuilder.Properties<AuditEventId>().HaveConversion<AuditEventIdConverter>();
        configurationBuilder.Properties<UserId>().HaveConversion<UserIdConverter>();
        return configurationBuilder;
    }

    private sealed class TenantIdConverter() : ValueConverter<TenantId, Guid>(id => id.Value, value => new TenantId(value));

    private sealed class EmployeeIdConverter() : ValueConverter<EmployeeId, Guid>(id => id.Value, value => new EmployeeId(value));

    private sealed class ShiftIdConverter() : ValueConverter<ShiftId, Guid>(id => id.Value, value => new ShiftId(value));

    private sealed class ClockEventIdConverter() : ValueConverter<ClockEventId, Guid>(id => id.Value, value => new ClockEventId(value));

    private sealed class AuditEventIdConverter() : ValueConverter<AuditEventId, Guid>(id => id.Value, value => new AuditEventId(value));

    private sealed class UserIdConverter() : ValueConverter<UserId, Guid>(id => id.Value, value => new UserId(value));
}
