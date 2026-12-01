using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Attendance.EndToEnd.Tests;

public sealed class OpenApiTests(AppHostFixture fixture)
{
    private const string RewriteVariable = "ATTENDANCE_WRITE_OPENAPI";
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true, NewLine = "\n" };

    [Fact]
    public async Task PublishedDocumentMatchesTheApi()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var browser = fixture.NewBrowser();

        using var response = await browser.GetAsync("/openapi/v1.json", cancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var live = JsonNode.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        var published = Path.Combine(RepositoryRoot(), "docs", "openapi", "v1.json");
        if (string.Equals(Environment.GetEnvironmentVariable(RewriteVariable), "1", StringComparison.Ordinal))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(published)!);
            await File.WriteAllTextAsync(published, live!.ToJsonString(Indented) + "\n", cancellationToken);
        }

        var committed = JsonNode.Parse(await File.ReadAllTextAsync(published, cancellationToken));
        JsonNode.DeepEquals(live, committed).ShouldBeTrue($"docs/openapi/v1.json is out of date; run the end-to-end tests once with {RewriteVariable}=1 and commit the file.");
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Attendance.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("The repository root was not found.");
    }
}
