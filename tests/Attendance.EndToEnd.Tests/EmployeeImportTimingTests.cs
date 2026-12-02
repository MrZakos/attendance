using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace Attendance.EndToEnd.Tests;

[Collection(SerialTiming.Name)]
public sealed class EmployeeImportTimingTests(AppHostFixture fixture)
{
    private static readonly TimeSpan FullFileBudget = TimeSpan.FromSeconds(30);

    [Fact]
    public async Task AFullFileImportsInUnderThirtySeconds()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var file = new StringBuilder("personnelNumber,displayName,localName\n");
        for (var number = 1; number <= 500; number++)
        {
            file.Append(CultureInfo.InvariantCulture, $"F-{number},Person {number},person{number}\n");
        }

        var watch = Stopwatch.StartNew();
        var rows = await EmployeeImportTests.ImportedAsync(company, file.ToString(), cancellationToken);
        watch.Stop();

        rows.Length.ShouldBe(500);
        EmployeeImportTests.Outcomes(rows).Distinct(StringComparer.Ordinal).ShouldBe(["Added"]);
        TestContext.Current.TestOutputHelper?.WriteLine($"500 rows imported in {watch.Elapsed.TotalSeconds:F1} s");
        watch.Elapsed.ShouldBeLessThan(FullFileBudget);
    }
}
