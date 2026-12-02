using System.Text.Json;
using Attendance.Application.Accounts;
using Attendance.Application.Audit;
using Attendance.Application.Companies;
using Attendance.Application.Employees.AddEmployee;
using Attendance.Application.Messaging;
using Attendance.Application.Teams;
using Attendance.Domain.Accounts;
using Attendance.Domain.Identity;

namespace Attendance.Application.Employees.ImportEmployees;

public sealed class ImportEmployeesHandler(
    ICompanyRegistry companies,
    ITeamDirectory teams,
    IEmployeeRoster roster,
    IAccountDirectory accounts,
    ICommandHandler<AddEmployeeCommand, AddEmployeeResult> add,
    IAuditLog audit)
    : ICommandHandler<ImportEmployeesCommand, EmployeeImportResult>
{
    public async Task<EmployeeImportResult> HandleAsync(ImportEmployeesCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (await companies.FindAsync(command.Company, cancellationToken) is not { } record)
        {
            return new EmployeeImportCompanyMissing();
        }

        if (!record.Company.IsActive)
        {
            return new EmployeeImportCompanyInactive();
        }

        var parse = EmployeeCsv.Parse(command.Csv);
        if (parse is EmployeeCsvMalformed malformed)
        {
            return new EmployeeImportRejected([new ImportProblem(malformed.Line, "file", malformed.Code)], []);
        }

        var parsed = (EmployeeCsvParsed)parse;

        var teamIds = (await teams.ListAsync(command.Company, cancellationToken))
            .ToDictionary(team => team.Name, team => team.Id, StringComparer.OrdinalIgnoreCase);
        var rows = parsed.Rows.Select(row => Candidate.Of(row, record.Company.Code, teamIds)).ToList();
        MarkDuplicates(rows);
        await MarkExistingAsync(command.Company, rows, cancellationToken);
        var problems = rows.SelectMany(row => row.Problems).OrderBy(problem => problem.Line).ToList();
        if (problems.Count > 0)
        {
            var unknownTeams = rows
                .Where(row => row.Problems.Exists(problem => string.Equals(problem.Code, "unknown", StringComparison.Ordinal)))
                .Select(row => row.TeamName!)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            return new EmployeeImportRejected(problems, unknownTeams);
        }

        var imported = new List<ImportedRow>();
        foreach (var row in rows)
        {
            imported.Add(row.Existing is { } existing
                ? new ImportedRow(row.Line, row.PersonnelNumber, row.Name!.Value.ToString(), ImportOutcome.Unchanged, existing, null, null)
                : await AddAsync(command, row));
        }

        await audit.WriteAsync(
            command.Company,
            new AuditEntry(
                AuditActors.User(command.Admin),
                "employees.imported",
                AuditActors.Company(command.Company),
                JsonSerializer.Serialize(new
                {
                    Added = imported.Count(row => row.Outcome == ImportOutcome.Added),
                    Unchanged = imported.Count(row => row.Outcome == ImportOutcome.Unchanged),
                    Failed = imported.Count(row => row.Outcome == ImportOutcome.Failed),
                })),
            CancellationToken.None);
        return new EmployeesImported(imported);
    }

    private async Task<ImportedRow> AddAsync(ImportEmployeesCommand command, Candidate row)
    {
        var name = row.Name!.Value.ToString();
        var result = await add.HandleAsync(
            new AddEmployeeCommand(command.Company, command.Admin, row.PersonnelNumber, row.DisplayName, row.LocalName, row.Team?.Value),
            CancellationToken.None);
        return result switch
        {
            EmployeeAdded added => new ImportedRow(row.Line, row.PersonnelNumber, name, ImportOutcome.Added, added.Employee, added.ActivationCode, null),
            EmployeePersonnelNumberTaken => Failed(row, name, "personnel-number-taken"),
            EmployeeSignInNameTaken => Failed(row, name, "sign-in-name-taken"),
            EmployeeTeamMissing => Failed(row, name, "team-missing"),
            EmployeeCompanyInactive => Failed(row, name, "company-suspended"),
            EmployeeCompanyMissing => Failed(row, name, "company-missing"),
            EmployeeRejected rejected => Failed(row, name, $"invalid-{rejected.Field}"),
        };
    }

    private static ImportedRow Failed(Candidate row, string name, string problem) =>
        new(row.Line, row.PersonnelNumber, name, ImportOutcome.Failed, null, null, problem);

    private static void MarkDuplicates(List<Candidate> rows)
    {
        foreach (var repeated in rows.Where(row => row.PersonnelNumber.Length > 0).GroupBy(row => row.PersonnelNumber, StringComparer.OrdinalIgnoreCase).Where(group => group.Count() > 1))
        {
            foreach (var row in repeated.Skip(1))
            {
                row.Problems.Add(new ImportProblem(row.Line, "personnelNumber", "duplicate"));
            }
        }

        foreach (var repeated in rows.Where(row => row.Name is not null).GroupBy(row => row.Name!.Value.ToString(), StringComparer.Ordinal).Where(group => group.Count() > 1))
        {
            foreach (var row in repeated.Skip(1))
            {
                row.Problems.Add(new ImportProblem(row.Line, "localName", "duplicate"));
            }
        }
    }

    private async Task MarkExistingAsync(TenantId company, List<Candidate> rows, CancellationToken cancellationToken)
    {
        var named = rows.Where(row => row.Name is not null && row.PersonnelNumber.Length > 0).ToList();
        var found = await accounts.FindManyAsync(company, [.. named.Select(row => row.Name!.Value)], cancellationToken);
        var employees = await roster.FindManyAsync(
            company,
            [.. named.Select(row => row.PersonnelNumber)],
            [.. found.Values.Select(account => account.User)],
            cancellationToken);
        var byNumber = employees.ToDictionary(employee => employee.PersonnelNumber, StringComparer.OrdinalIgnoreCase);
        var employed = employees.Select(employee => employee.User).ToHashSet();
        foreach (var row in named)
        {
            var account = found.GetValueOrDefault(row.Name!.Value.ToString());
            if (byNumber.TryGetValue(row.PersonnelNumber, out var holder))
            {
                if (account is not null && holder.User == account.User)
                {
                    row.Existing = holder.Id;
                }
                else
                {
                    row.Problems.Add(new ImportProblem(row.Line, "personnelNumber", "taken"));
                }
            }
            else if (account is not null && (employed.Contains(account.User) || !account.PendingEmployee))
            {
                row.Problems.Add(new ImportProblem(row.Line, "localName", "taken"));
            }
        }
    }

    private sealed class Candidate
    {
        public int Line { get; private init; }

        public string PersonnelNumber { get; private init; } = string.Empty;

        public string DisplayName { get; private init; } = string.Empty;

        public string LocalName { get; private init; } = string.Empty;

        public SignInName? Name { get; private init; }

        public string? TeamName { get; private init; }

        public TeamId? Team { get; private init; }

        public EmployeeId? Existing { get; set; }

        public List<ImportProblem> Problems { get; } = [];

        public static Candidate Of(EmployeeCsvRow row, string companyCode, Dictionary<string, TeamId> teams)
        {
            if (row.Fields.Count is not (3 or 4))
            {
                var broken = new Candidate { Line = row.Line };
                broken.Problems.Add(new ImportProblem(row.Line, "row", "columns"));
                return broken;
            }

            var number = row.Fields[0].Trim();
            var local = row.Fields[2].Trim();
            var teamName = row.Fields.Count == 4 && row.Fields[3].Trim() is { Length: > 0 } typed ? typed : null;
            var candidate = new Candidate
            {
                Line = row.Line,
                PersonnelNumber = number,
                DisplayName = EmployeeNames.Clean(row.Fields[1]) ?? string.Empty,
                LocalName = local,
                Name = SignInName.TryCreate(local, companyCode, out var name) ? name : null,
                TeamName = teamName,
                Team = teamName is not null && teams.TryGetValue(teamName, out var team) ? team : null,
            };
            candidate.Check(number.Length == 0, "personnelNumber", "required");
            candidate.Check(number.Length > AddEmployeeHandler.LongestPersonnelNumber, "personnelNumber", "too-long");
            candidate.Check(number.Length > 0 && !PersonnelNumbers.IsWellFormed(number), "personnelNumber", "invalid");
            candidate.Check(candidate.DisplayName.Length == 0, "displayName", "invalid");
            candidate.Check(candidate.Name is null, "localName", "invalid");
            candidate.Check(teamName is not null && candidate.Team is null, "team", "unknown");
            return candidate;
        }

        private void Check(bool failed, string field, string code)
        {
            if (failed)
            {
                Problems.Add(new ImportProblem(Line, field, code));
            }
        }
    }
}
