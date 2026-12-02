using Attendance.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Attendance.Infrastructure.Persistence;

internal static class TypedIdConversions
{
    public static ModelConfigurationBuilder AddTypedIdConversions(this ModelConfigurationBuilder configurationBuilder)
    {
        return configurationBuilder
            .Convert<TenantId, TenantIdConverter>()
            .Convert<EmployeeId, EmployeeIdConverter>()
            .Convert<ShiftId, ShiftIdConverter>()
            .Convert<ClockEventId, ClockEventIdConverter>()
            .Convert<ShiftCorrectionId, ShiftCorrectionIdConverter>()
            .Convert<AuditEventId, AuditEventIdConverter>()
            .Convert<UserId, UserIdConverter>()
            .Convert<TeamId, TeamIdConverter>();
    }

    private static ModelConfigurationBuilder Convert<TId, TConverter>(this ModelConfigurationBuilder configurationBuilder)
        where TConverter : ValueConverter
    {
        configurationBuilder.Properties<TId>().HaveConversion<TConverter>();
        configurationBuilder.DefaultTypeMapping<TId>().HasConversion<TConverter>();
        return configurationBuilder;
    }

    private sealed class TenantIdConverter() : ValueConverter<TenantId, Guid>(id => id.Value, value => new TenantId(value));

    private sealed class EmployeeIdConverter() : ValueConverter<EmployeeId, Guid>(id => id.Value, value => new EmployeeId(value));

    private sealed class ShiftIdConverter() : ValueConverter<ShiftId, Guid>(id => id.Value, value => new ShiftId(value));

    private sealed class ClockEventIdConverter() : ValueConverter<ClockEventId, Guid>(id => id.Value, value => new ClockEventId(value));

    private sealed class ShiftCorrectionIdConverter() : ValueConverter<ShiftCorrectionId, Guid>(id => id.Value, value => new ShiftCorrectionId(value));

    private sealed class AuditEventIdConverter() : ValueConverter<AuditEventId, Guid>(id => id.Value, value => new AuditEventId(value));

    private sealed class UserIdConverter() : ValueConverter<UserId, Guid>(id => id.Value, value => new UserId(value));

    private sealed class TeamIdConverter() : ValueConverter<TeamId, Guid>(id => id.Value, value => new TeamId(value));
}
