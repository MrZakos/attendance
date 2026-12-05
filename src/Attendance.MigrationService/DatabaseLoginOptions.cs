namespace Attendance.MigrationService;

internal sealed class DatabaseLoginOptions
{
    public const string Api = "ApiLogin";
    public const string Worker = "WorkerLogin";
    public const string SectionPrefix = "Database:";

    public string? Name { get; set; }

    public string? Password { get; set; }

    public Guid? ClientId { get; set; }
}
