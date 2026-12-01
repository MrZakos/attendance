using Attendance.Application.Accounts;
using Attendance.Domain.Identity;

namespace Attendance.Application.Employees;

public sealed record EmployeePasswordReset(EmployeeId Employee, string SignInName, IssuedActivationCode ActivationCode) : EmployeeResult;
