using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Attendance.Testing;

namespace Attendance.Api.Tests;

public sealed class OpenApiTests(ApiHost host) : IClassFixture<ApiHost>
{
    private const string RewriteVariable = "ATTENDANCE_WRITE_OPENAPI";
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true, NewLine = "\n" };

    [Fact]
    public async Task PublishedDocumentMatchesTheApi()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = host.CreateClient();

        using var response = await client.GetAsync(new Uri("/openapi/v1.json", UriKind.Relative), cancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var live = JsonNode.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        var published = RepositoryFiles.PathOf("docs", "openapi", "v1.json");
        if (string.Equals(Environment.GetEnvironmentVariable(RewriteVariable), "1", StringComparison.Ordinal))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(published)!);
            await File.WriteAllTextAsync(published, live!.ToJsonString(Indented) + "\n", cancellationToken);
        }

        var committed = JsonNode.Parse(await File.ReadAllTextAsync(published, cancellationToken));
        JsonNode.DeepEquals(live, committed).ShouldBeTrue($"docs/openapi/v1.json is out of date; run dotnet test tests/Attendance.Api.Tests once with {RewriteVariable}=1 and commit the file.");
    }
}
