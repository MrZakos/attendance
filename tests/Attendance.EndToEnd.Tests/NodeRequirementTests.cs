using Attendance.AppHost;

namespace Attendance.EndToEnd.Tests;

public sealed class NodeRequirementTests
{
    private const string Range = "^24.15.0 || >=26.0.0";
    private const string Pinned = "24.22.3";

    [Theory]
    [InlineData("v24.15.0")]
    [InlineData("v24.22.3")]
    [InlineData("24.99.0")]
    [InlineData("v26.0.0")]
    [InlineData("v24.16.0-rc.1")]
    [InlineData("v27.1.0-nightly20270101")]
    public void VersionsTheRangeAcceptsPass(string installed) =>
        NodeRequirement.RefusalOf(Range, installed, Pinned).ShouldBeNull();

    [Theory]
    [InlineData("v16.14.2")]
    [InlineData("v24.14.9")]
    [InlineData("v25.0.0")]
    [InlineData("v25.9.1")]
    [InlineData("v25.0.0-rc.1")]
    [InlineData("v24.15.0-rc.1")]
    [InlineData("v26.0.0-rc.1")]
    [InlineData("not a version")]
    public void OtherVersionsAreRefusedWithTheWayOut(string installed)
    {
        var refusal = NodeRequirement.RefusalOf(Range, installed, Pinned).ShouldNotBeNull();

        refusal.ShouldContain($"the node on PATH is {installed}");
        refusal.ShouldContain(Range);
        refusal.ShouldContain($"Put Node {Pinned}");
        refusal.ShouldContain("Web__DevServer=false");
    }

    [Fact]
    public void AMissingNodeIsNamed() =>
        NodeRequirement.RefusalOf(Range, null, Pinned).ShouldNotBeNull().ShouldContain("no node on PATH answered node --version");

    [Theory]
    [InlineData("~24.15.0")]
    [InlineData("24.x")]
    [InlineData(">=24")]
    [InlineData("^24.15.0 || <27.0.0")]
    [InlineData(">=24.15.0-0 <25.0.0")]
    [InlineData("^24.15.0 - 30.0.0")]
    [InlineData("^24.15")]
    public void RangesTheCheckCannotReadAreRefusedOutright(string range) =>
        Should.Throw<InvalidOperationException>(() => NodeRequirement.RefusalOf(range, "v24.22.3", Pinned)).Message.ShouldContain("cannot read");

    [Fact]
    public void TheWebAppsOwnRangeIsReadableAndAcceptsItsPinnedVersion()
    {
        var app = RepositoryFiles.PathOf("web", "attendance-web");
        var pinned = NodeRequirement.PinnedOf(app);

        NodeRequirement.RefusalOf(NodeRequirement.RangeOf(app), pinned, pinned).ShouldBeNull();
    }
}
