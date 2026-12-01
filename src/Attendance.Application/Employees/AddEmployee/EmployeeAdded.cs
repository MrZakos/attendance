using Attendance.Application.Accounts;
using Attendance.Domain.Identity;

namespace Attendance.Application.Employees.AddEmployee;

public sealed record EmployeeAdded(EmployeeId Employee, string PersonnelNumber, string DisplayName, string SignInName, IssuedActivationCode ActivationCode) : AddEmployeeResult;
