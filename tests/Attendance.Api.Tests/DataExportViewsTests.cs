using System.Globalization;
using System.Reflection;
using System.Text;
using Attendance.Api.Employees;
using Attendance.Application.Employees;
using Attendance.Application.Employees.ExportEmployeeData;
using Attendance.Domain.Employees;
using Attendance.Domain.Identity;

namespace Attendance.Api.Tests;

public sealed class DataExportViewsTests
{
    private static readonly string[] SecretNames =
        ["PasswordHash", "SecurityStamp", "ConcurrencyStamp", "Ticket", "CodeHash", "CredentialId", "PublicKey", "ProviderResponse", "AuthenticatorKey", "RowVersion", "IdempotencyKey", "Key", "Value", "Token", "Hash", "Stamp", "Secret", "Password"];

    [Theory]
    [InlineData("P-1", "employee-data-P-1-2026-12-03.json")]
    [InlineData("HR/7", "employee-data-HR_7-2026-12-03.json")]
    [InlineData("../7", "employee-data-.._7-2026-12-03.json")]
    public void TheFileNameCarriesThePersonnelNumberAndTheCompanyDate(string personnelNumber, string expected) =>
        DataExportViews.FileName(personnelNumber, new DateOnly(2026, 12, 3)).ShouldBe(expected);

    [Fact]
    public void NoSecretOrEmployeeVersionHasAPlaceInTheFile()
    {
        var names = PropertyNames(typeof(EmployeeDataExportResponse), []).ToList();

        names.Contains("PersonnelNumber", StringComparer.Ordinal).ShouldBeTrue();
        names.ShouldNotContain(name => SecretNames.Contains(name, StringComparer.OrdinalIgnoreCase));
        typeof(ExportedEmployeeResponse).GetProperty("Version").ShouldBeNull();
    }

    [Fact]
    public void TheEmployeeAndTheAuditDataComeAcrossWithoutTheVersion()
    {
        var employee = new EmployeeView(
            new EmployeeId(Guid.NewGuid()),
            new UserId(Guid.NewGuid()),
            "HR/7",
            "Anna Muster",
            "anna@muster",
            null,
            EmployeeStatus.Inactive,
            Activated: true,
            AccountActive: false,
            "row-version.secret-stamp");
        var at = DateTimeOffset.Parse("2026-12-02T10:00:00Z", CultureInfo.InvariantCulture);
        var export = new EmployeeDataExport(
            at,
            new DateOnly(2026, 12, 2),
            "Europe/Zurich",
            employee,
            null,
            [],
            null,
            [],
            [new ExportedAuditEvent(at, "employee.renamed", "Company Admin", "Employee/1", "{\"From\":\"Ann\",\"To\":\"Anna\"}"), new ExportedAuditEvent(at, "shift.corrected", "self", null, null)]);

        var json = Encoding.UTF8.GetString(DataExportViews.Json(export));
        var response = DataExportViews.Response(export);

        json.ShouldNotContain("secret-stamp");
        json.ShouldContain("\"personnelNumber\":\"HR/7\"");
        json.ShouldContain("\"status\":\"Inactive\"");
        response.AuditEvents[0].Data!.Value.GetProperty("To").GetString().ShouldBe("Anna");
        response.AuditEvents[1].Data.ShouldBeNull();
        response.AuditEvents[1].Entity.ShouldBeNull();
        response.Account.ShouldBeNull();
    }

    private static IEnumerable<string> PropertyNames(Type type, HashSet<Type> seen)
    {
        var element = Nullable.GetUnderlyingType(type) ?? (type.IsArray ? type.GetElementType()! : type);
        if (!seen.Add(element) || element.Namespace?.StartsWith("Attendance", StringComparison.Ordinal) != true)
        {
            yield break;
        }

        foreach (var property in element.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            yield return property.Name;
            foreach (var nested in PropertyNames(property.PropertyType, seen))
            {
                yield return nested;
            }
        }
    }
}
