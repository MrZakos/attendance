namespace Attendance.MigrationService;

internal sealed class OperatorOptions
{
    public const string SectionName = "Platform:Operator";
    public const string DefaultSignInName = "operator@platform";

    public string? SignInName { get; set; }

    public string? ActivationCode { get; set; }
}
