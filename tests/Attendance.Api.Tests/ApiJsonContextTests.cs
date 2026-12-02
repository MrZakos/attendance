using Attendance.Api.Json;

namespace Attendance.Api.Tests;

public sealed class ApiJsonContextTests
{
    private static readonly string[] SourceGeneratedAreas = ["Attendance.Api.Employees", "Attendance.Api.Clocking", "Attendance.Api.Platform", "Attendance.Api.Company", "Attendance.Api.Teams", "Attendance.Api.Shifts", "Attendance.Api.Audit", "Attendance.Api.Payroll"];

    [Fact]
    public void EveryRequestAndResponseOfTheBusinessEndpointsIsSourceGenerated()
    {
        var dtos = typeof(ApiJsonContext).Assembly.GetTypes()
            .Where(type => SourceGeneratedAreas.Contains(type.Namespace, StringComparer.Ordinal)
                && (type.Name.EndsWith("Request", StringComparison.Ordinal) || type.Name.EndsWith("Response", StringComparison.Ordinal)))
            .ToList();

        dtos.ShouldNotBeEmpty();
        foreach (var dto in dtos)
        {
            ApiJsonContext.Default.GetTypeInfo(dto).ShouldNotBeNull(dto.Name);
        }
    }
}
