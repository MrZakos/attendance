using Attendance.Api.Auth;

namespace Attendance.Api.Tests;

public sealed class PasskeyRulesTests
{
    [Theory]
    [InlineData("https://app.example.ch", false, null, "app.example.ch", false, true)]
    [InlineData("https://app.example.ch:8443", false, null, "app.example.ch", false, false)]
    [InlineData("http://app.example.ch", false, null, "app.example.ch", false, false)]
    [InlineData("https://app.example.ch/", false, null, "app.example.ch", false, false)]
    [InlineData("https://evil.example.ch", false, null, "app.example.ch", false, false)]
    [InlineData("https://app.example.ch", true, null, "app.example.ch", false, false)]
    [InlineData("https://app.example.ch", false, "https://other.example", "app.example.ch", false, false)]
    [InlineData("http://localhost:53261", false, null, "localhost", true, true)]
    [InlineData("http://localhost:53261", false, null, "localhost", false, false)]
    [InlineData("https://app.example.ch", false, null, null, false, false)]
    public void OnlyTheAppsOwnOriginMayUsePasskeys(string origin, bool crossOrigin, string? topOrigin, string? domain, bool development, bool allowed) =>
        PasskeyRules.IsAllowedOrigin(origin, crossOrigin, topOrigin, domain, development).ShouldBe(allowed);

    [Theory]
    [InlineData("attendance.example.ch", true)]
    [InlineData("localhost", false)]
    [InlineData("Attendance.example.ch", false)]
    [InlineData("https://attendance.example.ch", false)]
    [InlineData("192.168.1.10", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void ProductionNeedsARealHostName(string? domain, bool accepted) =>
        PasskeyRules.IsProductionDomain(domain).ShouldBe(accepted);
}
