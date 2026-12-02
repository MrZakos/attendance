using System.Text.RegularExpressions;
using Attendance.Application.Audit;
using Attendance.Domain.Identity;
using Attendance.Infrastructure.Employees;
using Attendance.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Attendance.Infrastructure.Tests;

public sealed class EmployeeDataReadsTests
{
    [Theory]
    [InlineData(3)]
    [InlineData(3_000)]
    public void TheAuditReadSendsThePersonsEntitiesAsOneJsonParameterWhateverTheCount(int count)
    {
        using var db = new DesignTimeDbContextFactory().CreateDbContext([]);
        var entities = Enumerable.Range(0, count).Select(_ => AuditActors.Shift(new ShiftId(Guid.NewGuid()))).ToArray();

        var sql = EfEmployeeDataReads.AuditAbout(db, new TenantId(Guid.NewGuid()), "user:probe", entities).ToQueryString();

        Regex.Count(sql, "OPENJSON\\(").ShouldBe(1);
        Regex.Count(sql, "^DECLARE ", RegexOptions.Multiline).ShouldBe(4);
    }
}
