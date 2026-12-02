using Attendance.Application.Corrections.GetShiftHistory;
using Attendance.Domain.Identity;

namespace Attendance.Application.Employees.ExportEmployeeData;

public sealed record EmployeePunch(ShiftId Shift, PunchView Punch);
