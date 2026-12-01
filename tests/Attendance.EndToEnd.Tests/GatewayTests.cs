using System.Net;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Attendance.EndToEnd.Tests;

public sealed class GatewayTests(AppHostFixture fixture)
{
    [Fact]
    public async Task TheGatewayAnswersItsOwnHealthAndForwardsTheRest()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = fixture.Application.CreateHttpClient("gateway");

        using var health = await client.GetAsync(new Uri("/health", UriKind.Relative), cancellationToken);
        using var session = await client.GetAsync(new Uri("/auth/session", UriKind.Relative), cancellationToken);

        health.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await health.Content.ReadAsStringAsync(cancellationToken)).ShouldBe("Healthy");
        session.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await session.Content.ReadAsStringAsync(cancellationToken)).ShouldContain("signedIn");
    }

    [Fact]
    public void OnlyTheGatewayIsPublished()
    {
        var model = fixture.Application.Services.GetRequiredService<DistributedApplicationModel>();

        var published = model.Resources
            .Where(resource => resource.Annotations.OfType<EndpointAnnotation>().Any(endpoint => endpoint.IsExternal))
            .Select(resource => resource.Name)
            .ToList();

        published.ShouldBe(["gateway"]);
    }
}
