using Attendance.Domain.Identity;

namespace Attendance.Application.Shifts.ListPeople;

public sealed record ListPeopleQuery(TenantId Company, UserId Actor, bool ActsAsAdmin);
