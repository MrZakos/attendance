namespace Attendance.MigrationService;

internal sealed class OperatorOptions
{
    public const string SectionName = "Platform:Operator";

    public string? SignInName { get; set; }

    public string? ActivationCode { get; set; }
}
