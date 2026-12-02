using Attendance.Application.Corrections.GetShiftHistory;
using Attendance.Domain.Identity;

namespace Attendance.Application.Employees.ExportEmployeeData;

public sealed record EmployeeCorrection(ShiftId Shift, CorrectionView Correction);
