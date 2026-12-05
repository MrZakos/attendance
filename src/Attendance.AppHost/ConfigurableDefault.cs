using Aspire.Hosting.Publishing;

namespace Attendance.AppHost;

internal sealed class ConfigurableDefault(string value) : ParameterDefault
{
    public override string GetDefaultValue() => value;

    public override void WriteToManifest(ManifestPublishingContext context) =>
        context.Writer.WriteString("value", value);
}
