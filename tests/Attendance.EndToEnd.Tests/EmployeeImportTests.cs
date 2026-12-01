using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;

namespace Attendance.EndToEnd.Tests;

public sealed class EmployeeImportTests(AppHostFixture fixture)
{
    private const string Import = "/api/v1/employees/import";
    private const string Csv = "text/csv";
    private static readonly TimeSpan GatewayLimit = TimeSpan.FromSeconds(30);

    [Fact]
    public async Task AnImportAddsEveryRowAndIsSafeToRepeat()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var (kitchen, _) = await Teams.CreateAsync(company, "Kitchen", cancellationToken);
        const string File = "\uFEFFpersonnelNumber;displayName;localName;team\r\nP-1;Anna Meier;anna;kitchen\r\nP-2;\"Huber; Ben\";ben;\r\n";

        var first = await ImportedAsync(company, File, cancellationToken);
        var again = await ImportedAsync(company, File, cancellationToken);

        Outcomes(first).ShouldBe(["Added", "Added"]);
        Outcomes(again).ShouldBe(["Unchanged", "Unchanged"]);
        again.ShouldAllBe(row => row.GetProperty("activationCode").ValueKind == JsonValueKind.Null);
        var anna = first[0].GetProperty("signInName").GetString()!;
        (await fixture.TeamOfAsync(anna, cancellationToken)).ShouldBe(kitchen);
        using var browser = fixture.NewBrowser();
        await browser.ActivateAsync(anna, first[0].GetProperty("activationCode").GetString()!, People.Password, cancellationToken);
        var audits = await fixture.AuditAsync(company.Id, "employees.imported", cancellationToken);
        audits.Select(row => (string)row[0]).ShouldBe(["{\"Added\":2,\"Unchanged\":0,\"Failed\":0}", "{\"Added\":0,\"Unchanged\":2,\"Failed\":0}"]);
    }

    [Fact]
    public async Task AFileWithUnknownTeamsOrBadRowsIsRejectedWhole()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);

        using var response = await company.Admin.PostTextAsync(
            Import,
            "personnelNumber,displayName,localName,team\nP-1,Anna,anna,Bakery\nP-2,Ben,ben,Garden\n,Cara,cara\nP-4,Dora,admin\n",
            Csv,
            cancellationToken);

        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest, body);
        var problem = JsonSerializer.Deserialize<JsonElement>(body);
        problem.GetProperty("code").GetString().ShouldBe("import-rejected");
        problem.GetProperty("unknownTeams").EnumerateArray().Select(team => team.GetString()).ShouldBe(["Bakery", "Garden"]);
        problem.GetProperty("errors").GetProperty("line 4: personnelNumber")[0].GetString().ShouldBe("required");
        problem.GetProperty("errors").GetProperty("line 5: localName")[0].GetString().ShouldBe("taken");
        (await Employees.ReadAsync(company, Employees.Path, cancellationToken)).GetProperty("items").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task OnlyCsvOfAtMostOneMegabyteIsRead()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);

        using (var json = await company.Admin.PostTextAsync(Import, "{}", "application/json", cancellationToken))
        {
            json.StatusCode.ShouldBe(HttpStatusCode.UnsupportedMediaType);
            (await BrowserClient.ProblemCodeAsync(json, cancellationToken)).ShouldBe("unsupported-media-type");
        }

        using (var notUtf8 = await company.Admin.PostContentAsync(Import, Bytes([0x70, 0xFF, 0xFE, 0x0A]), cancellationToken))
        {
            notUtf8.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
            (await BrowserClient.ProblemCodeAsync(notUtf8, cancellationToken)).ShouldBe("csv-not-utf8");
        }

        using var large = await company.Admin.PostTextAsync(Import, new string('x', 1024 * 1024 + 1), Csv, cancellationToken);
        large.StatusCode.ShouldBe(HttpStatusCode.RequestEntityTooLarge);
    }

    [Fact]
    public async Task AFullFileImportsWithinTheGatewayTimeLimit()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var file = new StringBuilder("personnelNumber,displayName,localName\n");
        for (var number = 1; number <= 500; number++)
        {
            file.Append(CultureInfo.InvariantCulture, $"F-{number},Person {number},person{number}\n");
        }

        var watch = Stopwatch.StartNew();
        var rows = await ImportedAsync(company, file.ToString(), cancellationToken);
        watch.Stop();

        rows.Length.ShouldBe(500);
        Outcomes(rows).Distinct(StringComparer.Ordinal).ShouldBe(["Added"]);
        TestContext.Current.TestOutputHelper?.WriteLine($"500 rows imported in {watch.Elapsed.TotalSeconds:F1} s");
        watch.Elapsed.ShouldBeLessThan(GatewayLimit);
    }

    private static async Task<JsonElement[]> ImportedAsync(People.Company company, string file, CancellationToken cancellationToken)
    {
        using var response = await company.Admin.PostTextAsync(Import, file, Csv, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, body);
        response.Headers.CacheControl!.NoStore.ShouldBeTrue();
        return [.. JsonSerializer.Deserialize<JsonElement>(body).GetProperty("rows").EnumerateArray()];
    }

    private static ByteArrayContent Bytes(byte[] bytes)
    {
        var content = new ByteArrayContent(bytes);
        content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(Csv);
        return content;
    }

    private static string?[] Outcomes(JsonElement[] rows) => [.. rows.Select(row => row.GetProperty("result").GetString())];
}
