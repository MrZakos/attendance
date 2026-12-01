using Attendance.Domain.Identity;

namespace Attendance.Application.Accounts;

public sealed record EmployeeAccountProvided(UserId User, bool Renewed) : EmployeeAccountResult;
