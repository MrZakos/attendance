using System.Net;
using Aspire.Hosting.Testing;

namespace Attendance.EndToEnd.Tests;

public sealed class HealthTests(AppHostFixture fixture)
{
    [Fact]
    public async Task ApiReportsHealthyOnceTheDatabaseAndWorkerRun()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = fixture.Application.CreateHttpClient("api");

        using var response = await client.GetAsync(new Uri("/health", UriKind.Relative), cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        body.ShouldBe("Healthy");
    }
}
