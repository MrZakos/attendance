using System.Text.Json;
using Attendance.Application.Audit;
using Attendance.Domain.Identity;

namespace Attendance.Application.Employees;

public static class EmployeeAudit
{
    public static AuditEntry Entry(UserId admin, string action, EmployeeId employee, object data) =>
        new(AuditActors.User(admin), action, AuditActors.Employee(employee), JsonSerializer.Serialize(data));
}
