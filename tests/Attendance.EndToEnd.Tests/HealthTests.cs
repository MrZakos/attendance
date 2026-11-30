using System.Net;
using Aspire.Hosting.Testing;

namespace Attendance.EndToEnd.Tests;

public sealed class HealthTests(AppHostFixture fixture) : IClassFixture<AppHostFixture>
{
    [Fact]
    public async Task ApiReportsHealthyOnceTheDatabaseAndWorkerRun()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = fixture.Application.CreateHttpClient("api");

        using var response = await client.GetAsync(new Uri("/health", UriKind.Relative), cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", body);
    }
}
