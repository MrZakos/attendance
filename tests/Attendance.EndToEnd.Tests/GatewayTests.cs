using System.Net;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Attendance.EndToEnd.Tests;

public sealed class GatewayTests(AppHostFixture fixture)
{
    [Fact]
    public async Task TheGatewayForwardsToTheApi()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = fixture.Application.CreateHttpClient("gateway");

        using var session = await client.GetAsync(new Uri("/auth/session", UriKind.Relative), cancellationToken);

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
