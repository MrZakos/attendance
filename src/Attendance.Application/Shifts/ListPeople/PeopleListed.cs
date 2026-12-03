namespace Attendance.Application.Shifts.ListPeople;

public sealed record PeopleListed(IReadOnlyList<ReachableTeam> Teams, IReadOnlyList<ReachablePerson> People);
