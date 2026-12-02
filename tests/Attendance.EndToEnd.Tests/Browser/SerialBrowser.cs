namespace Attendance.EndToEnd.Tests.Browser;

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class SerialBrowser : ICollectionFixture<BrowserFixture>
{
    public const string Name = "Browser";
}
