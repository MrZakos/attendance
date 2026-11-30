namespace Attendance.MigrationService;

internal sealed class ApiLoginOptions
{
    public const string SectionName = "Database:ApiLogin";

    public string? Name { get; set; }

    public string? Password { get; set; }
}
