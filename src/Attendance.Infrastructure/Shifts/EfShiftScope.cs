using Attendance.Application.Shifts;
using Attendance.Domain.Identity;
using Attendance.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Attendance.Infrastructure.Shifts;

internal sealed class EfShiftScope(AttendanceDbContext db) : IShiftScope
{
    public Task<ShiftOwner?> EmployeeAsync(TenantId company, EmployeeId employee, CancellationToken cancellationToken) =>
        db.Employees.AsNoTracking()
            .Where(candidate => candidate.TenantId == company && candidate.Id == employee)
            .Select(candidate => new ShiftOwner(candidate.Id, candidate.UserId, candidate.TeamId))
            .SingleOrDefaultAsync(cancellationToken);

    public Task<ShiftOwner?> ShiftOwnerAsync(TenantId company, ShiftId shift, CancellationToken cancellationToken) =>
        (from candidate in db.Shifts.AsNoTracking()
         join employee in db.Employees.AsNoTracking()
             on new { candidate.TenantId, candidate.EmployeeId } equals new { employee.TenantId, EmployeeId = employee.Id }
         where candidate.TenantId == company && candidate.Id == shift
         select new ShiftOwner(employee.Id, employee.UserId, employee.TeamId))
        .SingleOrDefaultAsync(cancellationToken);

    public Task<bool> ManagesAsync(TenantId company, UserId manager, TeamId team, CancellationToken cancellationToken) =>
        db.TeamManagers.AnyAsync(
            link => link.TenantId == company
                && link.TeamId == team
                && db.Employees.Any(employee => employee.TenantId == company && employee.Id == link.EmployeeId && employee.UserId == manager),
            cancellationToken);

    public Task<bool> ManagesAnyTeamAsync(TenantId company, UserId manager, CancellationToken cancellationToken) =>
        db.TeamManagers.AnyAsync(
            link => link.TenantId == company
                && db.Employees.Any(employee => employee.TenantId == company && employee.Id == link.EmployeeId && employee.UserId == manager),
            cancellationToken);
}
