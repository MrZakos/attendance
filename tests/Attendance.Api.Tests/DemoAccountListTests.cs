using System.Net;
using System.Text.Json;
using Attendance.Infrastructure.Demo;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Attendance.Api.Tests;

public sealed class DemoAccountListTests(ApiHost host) : IClassFixture<ApiHost>
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task WhileTheDemoIsOnTheSignInPageGetsTheFourAccountsInOrder()
    {
        await using var demo = host.WithWebHostBuilder(builder => builder.UseSetting("Demo:Enabled", "true"));

        var listed = await ListAsync(demo);

        listed.ShouldBe([.. DemoCredentials.All.Select(person => new Listed(person.Role.ToString(), person.SignInName, person.Password))]);
        listed.Select(account => account.Role).ShouldBe(["Operator", "CompanyAdmin", "Manager", "Employee"]);
    }

    [Fact]
    public async Task WhileTheDemoIsOffOrNotSetTheListIsEmpty()
    {
        await using var off = host.WithWebHostBuilder(builder => builder.UseSetting("Demo:Enabled", "false"));

        (await ListAsync(off)).ShouldBeEmpty();
        (await ListAsync(host)).ShouldBeEmpty();
    }

    private static async Task<Listed[]> ListAsync(WebApplicationFactory<Program> factory)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = factory.CreateClient();
        using var response = await client.GetAsync(new Uri("/auth/demo-accounts", UriKind.Relative), cancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Headers.CacheControl.ShouldNotBeNull().NoStore.ShouldBeTrue();
        return JsonSerializer.Deserialize<Listed[]>(await response.Content.ReadAsStringAsync(cancellationToken), Web).ShouldNotBeNull();
    }

    private sealed record Listed(string Role, string SignInName, string Password);
}
