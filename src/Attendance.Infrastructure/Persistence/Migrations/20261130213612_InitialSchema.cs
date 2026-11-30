using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Attendance.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261130213612_InitialSchema : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Tenants",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                TimeZoneId = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                Status = table.Column<byte>(type: "tinyint", nullable: false),
                RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true),
                MissingClockOutLimitTicks = table.Column<long>(type: "bigint", nullable: false),
                RetentionYears = table.Column<int>(type: "int", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Tenants", x => x.Id);
                table.CheckConstraint("CK_Tenants_Id", "[Id] <> '00000000-0000-0000-0000-000000000000'");
                table.CheckConstraint("CK_Tenants_MissingClockOutLimit", "[MissingClockOutLimitTicks] > 0");
                table.CheckConstraint("CK_Tenants_RetentionYears", "[RetentionYears] >= 5");
            });

        migrationBuilder.CreateTable(
            name: "AuditEvents",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                At = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", precision: 7, nullable: false),
                Actor = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                Action = table.Column<string>(type: "varchar(100)", unicode: false, maxLength: 100, nullable: false),
                Entity = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                Data = table.Column<string>(type: "nvarchar(max)", nullable: false),
                CorrelationId = table.Column<string>(type: "varchar(100)", unicode: false, maxLength: 100, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AuditEvents", x => new { x.TenantId, x.Id });
                table.CheckConstraint("CK_AuditEvents_Data", "ISJSON([Data]) = 1");
                table.CheckConstraint("CK_AuditEvents_TenantId", "[TenantId] <> '00000000-0000-0000-0000-000000000000'");
                table.ForeignKey(
                    name: "FK_AuditEvents_Tenants_TenantId",
                    column: x => x.TenantId,
                    principalTable: "Tenants",
                    principalColumn: "Id");
            });

        migrationBuilder.CreateTable(
            name: "Employees",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                PersonnelNumber = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                Status = table.Column<byte>(type: "tinyint", nullable: false),
                RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Employees", x => new { x.TenantId, x.Id });
                table.CheckConstraint("CK_Employees_TenantId", "[TenantId] <> '00000000-0000-0000-0000-000000000000'");
                table.ForeignKey(
                    name: "FK_Employees_Tenants_TenantId",
                    column: x => x.TenantId,
                    principalTable: "Tenants",
                    principalColumn: "Id");
            });

        migrationBuilder.CreateTable(
            name: "IdempotencyKeys",
            columns: table => new
            {
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Key = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                RequestHash = table.Column<string>(type: "char(64)", unicode: false, fixedLength: true, maxLength: 64, nullable: false),
                ClaimToken = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ClaimedAtUtc = table.Column<DateTime>(type: "datetime2(3)", precision: 3, nullable: false),
                Status = table.Column<byte>(type: "tinyint", nullable: false),
                ResponseStatusCode = table.Column<int>(type: "int", nullable: true),
                ResponseBody = table.Column<string>(type: "nvarchar(max)", nullable: true),
                ExpiresAtUtc = table.Column<DateTime>(type: "datetime2(3)", precision: 3, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_IdempotencyKeys", x => new { x.TenantId, x.UserId, x.Key });
                table.CheckConstraint("CK_IdempotencyKeys_CompletedHasResponse", "[Status] <> 1 OR ([ResponseStatusCode] IS NOT NULL AND [ResponseBody] IS NOT NULL)");
                table.CheckConstraint("CK_IdempotencyKeys_TenantId", "[TenantId] <> '00000000-0000-0000-0000-000000000000'");
                table.ForeignKey(
                    name: "FK_IdempotencyKeys_Tenants_TenantId",
                    column: x => x.TenantId,
                    principalTable: "Tenants",
                    principalColumn: "Id");
            });

        migrationBuilder.CreateTable(
            name: "Shifts",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                EmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                WorkDate = table.Column<DateOnly>(type: "date", nullable: false),
                Status = table.Column<byte>(type: "tinyint", nullable: false),
                DurationTicks = table.Column<long>(type: "bigint", nullable: true),
                RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true),
                EndAt = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", precision: 7, nullable: true),
                EndOrigin = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                EndSource = table.Column<byte>(type: "tinyint", nullable: true),
                StartAt = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", precision: 7, nullable: false),
                StartOrigin = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                StartSource = table.Column<byte>(type: "tinyint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Shifts", x => new { x.TenantId, x.Id });
                table.CheckConstraint("CK_Shifts_ClosedHasEnd", "[Status] <> 1 OR [EndAt] IS NOT NULL");
                table.CheckConstraint("CK_Shifts_DurationMatchesTimes", "([EndAt] IS NULL AND [DurationTicks] IS NULL) OR ([EndAt] IS NOT NULL AND [DurationTicks] IS NOT NULL AND [DurationTicks] = DATEDIFF_BIG(nanosecond, [StartAt], [EndAt]) / 100)");
                table.CheckConstraint("CK_Shifts_EndAfterStart", "[EndAt] IS NULL OR [EndAt] > [StartAt]");
                table.CheckConstraint("CK_Shifts_EndComplete", "([EndAt] IS NULL AND [EndSource] IS NULL AND [EndOrigin] IS NULL) OR ([EndAt] IS NOT NULL AND [EndSource] IS NOT NULL AND [EndOrigin] IS NOT NULL)");
                table.CheckConstraint("CK_Shifts_OpenHasNoEnd", "[Status] <> 0 OR [EndAt] IS NULL");
                table.CheckConstraint("CK_Shifts_Status", "[Status] BETWEEN 0 AND 3");
                table.CheckConstraint("CK_Shifts_TenantId", "[TenantId] <> '00000000-0000-0000-0000-000000000000'");
                table.ForeignKey(
                    name: "FK_Shifts_Employees_TenantId_EmployeeId",
                    columns: x => new { x.TenantId, x.EmployeeId },
                    principalTable: "Employees",
                    principalColumns: new[] { "TenantId", "Id" });
            });

        migrationBuilder.CreateTable(
            name: "ClockEvents",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                EmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ShiftId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Kind = table.Column<byte>(type: "tinyint", nullable: false),
                OccurredAt = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", precision: 7, nullable: false),
                TimeZoneId = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                Provider = table.Column<string>(type: "varchar(50)", unicode: false, maxLength: 50, nullable: false),
                RoundTripTicks = table.Column<long>(type: "bigint", nullable: false),
                ProviderResponse = table.Column<string>(type: "nvarchar(max)", nullable: false),
                IdempotencyKey = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ClockEvents", x => new { x.TenantId, x.Id });
                table.CheckConstraint("CK_ClockEvents_ProviderResponse", "ISJSON([ProviderResponse]) = 1");
                table.CheckConstraint("CK_ClockEvents_RoundTrip", "[RoundTripTicks] >= 0");
                table.CheckConstraint("CK_ClockEvents_TenantId", "[TenantId] <> '00000000-0000-0000-0000-000000000000'");
                table.ForeignKey(
                    name: "FK_ClockEvents_Employees_TenantId_EmployeeId",
                    columns: x => new { x.TenantId, x.EmployeeId },
                    principalTable: "Employees",
                    principalColumns: new[] { "TenantId", "Id" });
                table.ForeignKey(
                    name: "FK_ClockEvents_Shifts_TenantId_ShiftId",
                    columns: x => new { x.TenantId, x.ShiftId },
                    principalTable: "Shifts",
                    principalColumns: new[] { "TenantId", "Id" });
            });

        migrationBuilder.CreateIndex(
            name: "IX_AuditEvents_At",
            table: "AuditEvents",
            columns: new[] { "TenantId", "At" });

        migrationBuilder.CreateIndex(
            name: "IX_ClockEvents_EmployeeOccurredAt",
            table: "ClockEvents",
            columns: new[] { "TenantId", "EmployeeId", "OccurredAt" });

        migrationBuilder.CreateIndex(
            name: "UX_ClockEvents_OnePunchOfEachKindPerShift",
            table: "ClockEvents",
            columns: new[] { "TenantId", "ShiftId", "Kind" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "UX_Employees_PersonnelNumber",
            table: "Employees",
            columns: new[] { "TenantId", "PersonnelNumber" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_IdempotencyKeys_Expires",
            table: "IdempotencyKeys",
            columns: new[] { "TenantId", "ExpiresAtUtc" });

        migrationBuilder.CreateIndex(
            name: "IX_Shifts_EmployeeWorkDate",
            table: "Shifts",
            columns: new[] { "TenantId", "EmployeeId", "WorkDate" });

        migrationBuilder.CreateIndex(
            name: "UX_Shifts_OneOpenPerEmployee",
            table: "Shifts",
            columns: new[] { "TenantId", "EmployeeId" },
            unique: true,
            filter: "[Status] = 0");

        migrationBuilder.AddTenantIsolation("Employees", "Shifts", "ClockEvents", "AuditEvents", "IdempotencyKeys");
        migrationBuilder.CreateAppRole();
        migrationBuilder.GrantToAppRole("Tenants", "SELECT");
        migrationBuilder.GrantToAppRole("Employees", "SELECT, INSERT, UPDATE");
        migrationBuilder.GrantToAppRole("Shifts", "SELECT, INSERT, UPDATE");
        migrationBuilder.GrantToAppRole("ClockEvents", "SELECT, INSERT");
        migrationBuilder.GrantToAppRole("AuditEvents", "SELECT, INSERT");
        migrationBuilder.GrantToAppRole("IdempotencyKeys", "SELECT, INSERT, UPDATE, DELETE");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropAppRole();
        migrationBuilder.DropTenantIsolation();

        migrationBuilder.DropTable(
            name: "AuditEvents");

        migrationBuilder.DropTable(
            name: "ClockEvents");

        migrationBuilder.DropTable(
            name: "IdempotencyKeys");

        migrationBuilder.DropTable(
            name: "Shifts");

        migrationBuilder.DropTable(
            name: "Employees");

        migrationBuilder.DropTable(
            name: "Tenants");
    }
}
