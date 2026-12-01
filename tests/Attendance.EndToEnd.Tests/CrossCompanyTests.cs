using System.Net;
using System.Text.Json.Nodes;

namespace Attendance.EndToEnd.Tests;

public sealed class CrossCompanyTests(AppHostFixture fixture)
{
    private const string ClientChosenKey = "Idempotency-Key";

    private static readonly string[] OperatorOnly =
    [
        "POST /api/v1/platform/tenants/{id}/admins path:id",
        "POST /api/v1/platform/tenants/{id}/suspend path:id",
        "POST /api/v1/platform/tenants/{id}/resume path:id",
    ];

    [Fact]
    public async Task EveryIdInTheContractIsNotFoundForAnotherCompany()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var mine = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var theirs = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var (myTeam, _) = await Teams.CreateAsync(mine, "Mine", cancellationToken);
        var (theirTeam, theirVersion) = await Teams.CreateAsync(theirs, "Theirs", cancellationToken);
        var theirEmployee = await fixture.EmployeeIdAsync((await People.HiredEmployeeAsync(theirs, "tim", cancellationToken)).SignInName, cancellationToken);
        var attempts = new Dictionary<string, Func<Task<HttpResponseMessage>>>(StringComparer.Ordinal)
        {
            ["PATCH /api/v1/teams/{id} path:id"] = () =>
                mine.Admin.SendAsync(HttpMethod.Patch, $"{Teams.Path}/{theirTeam}", new { name = "Taken" }, cancellationToken, ifMatch: $"\"{theirVersion}\""),
            ["PUT /api/v1/teams/{id}/managers path:id"] = () =>
                mine.Admin.SendAsync(HttpMethod.Put, $"{Teams.Path}/{theirTeam}/managers", new { employeeIds = Array.Empty<Guid>() }, cancellationToken),
            ["PUT /api/v1/teams/{id}/managers body:employeeIds"] = () =>
                mine.Admin.SendAsync(HttpMethod.Put, $"{Teams.Path}/{myTeam}/managers", new { employeeIds = new[] { theirEmployee } }, cancellationToken),
            ["POST /api/v1/employees body:teamId"] = () =>
                mine.Admin.PostAsync("/api/v1/employees", new { personnelNumber = "P-9001", displayName = "Ida", localName = "ida", teamId = theirTeam }, cancellationToken),
        };
        var contract = IdsIn(JsonNode.Parse(await File.ReadAllTextAsync(RepositoryFiles.PathOf("docs", "openapi", "v1.json"), cancellationToken))!).ToList();

        OperatorOnly.Where(id => !contract.Contains(id, StringComparer.Ordinal)).ShouldBeEmpty();
        attempts.Keys.Order(StringComparer.Ordinal).ShouldBe(contract.Except(OperatorOnly, StringComparer.Ordinal).Order(StringComparer.Ordinal));
        foreach (var (id, send) in attempts)
        {
            using var response = await send();
            response.StatusCode.ShouldBe(HttpStatusCode.NotFound, $"{id}: {await response.Content.ReadAsStringAsync(cancellationToken)}");
            (await BrowserClient.ProblemCodeAsync(response, cancellationToken)).ShouldBe("not-found", id);
        }
    }

    private static IEnumerable<string> IdsIn(JsonNode document)
    {
        var schemas = document["components"]?["schemas"]?.AsObject();
        foreach (var (path, operations) in document["paths"]!.AsObject())
        {
            foreach (var (method, operation) in operations!.AsObject())
            {
                var name = $"{method.ToUpperInvariant()} {path}";
                foreach (var parameter in operation!["parameters"]?.AsArray() ?? [])
                {
                    var parameterName = (string)parameter!["name"]!;
                    if (IsId(parameter["schema"]) && !string.Equals(parameterName, ClientChosenKey, StringComparison.OrdinalIgnoreCase))
                    {
                        yield return $"{name} {(string)parameter["in"]!}:{parameterName}";
                    }
                }

                var reference = (string?)operation["requestBody"]?["content"]?["application/json"]?["schema"]?["$ref"];
                if (reference is not null && schemas?[reference.Split('/')[^1]]?["properties"]?.AsObject() is { } properties)
                {
                    foreach (var (property, schema) in properties)
                    {
                        if (IsId(schema) || IsId(schema?["items"]))
                        {
                            yield return $"{name} body:{property}";
                        }
                    }
                }
            }
        }
    }

    private static bool IsId(JsonNode? schema) => string.Equals((string?)schema?["format"], "uuid", StringComparison.Ordinal);
}
