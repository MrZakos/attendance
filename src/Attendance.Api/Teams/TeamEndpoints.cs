using System.Security.Claims;
using Attendance.Api.Auth;
using Attendance.Application.Messaging;
using Attendance.Application.Teams;
using Attendance.Application.Teams.CreateTeam;
using Attendance.Application.Teams.ListTeams;
using Attendance.Application.Teams.RenameTeam;
using Attendance.Application.Teams.SetManagers;
using Attendance.Application.Tenancy;
using Attendance.Domain.Identity;

namespace Attendance.Api.Teams;

public static class TeamEndpoints
{
    public static RouteGroupBuilder MapTeamEndpoints(this RouteGroupBuilder api)
    {
        ArgumentNullException.ThrowIfNull(api);

        var teams = api.MapGroup("/teams").RequireAuthorization(Policies.CompanyAdmin).WithTags("Teams");
        teams.MapGet("/", ListAsync).Produces<TeamResponse[]>();
        teams.MapPost("/", CreateAsync)
            .AddOpenApiOperationTransformer(EntityTags.DocumentAnswer)
            .Produces<TeamResponse>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict);
        Versioned(teams.MapPatch("/{id:guid}", RenameAsync));
        Versioned(teams.MapPut("/{id:guid}/managers", SetManagersAsync));
        return api;
    }

    private static void Versioned(RouteHandlerBuilder endpoint) =>
        endpoint
            .AddOpenApiOperationTransformer(EntityTags.Document)
            .Produces<TeamResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired);

    private static async Task<IResult> ListAsync(
        ITenantContext tenants,
        IQueryHandler<ListTeamsQuery, IReadOnlyList<TeamView>> handler,
        CancellationToken cancellationToken)
    {
        var teams = await handler.HandleAsync(new ListTeamsQuery(tenants.RequiredCompany()), cancellationToken);
        return TypedResults.Ok(teams.Select(Response).ToArray());
    }

    private static async Task<IResult> CreateAsync(
        CreateTeamRequest request,
        ClaimsPrincipal principal,
        ITenantContext tenants,
        ICommandHandler<CreateTeamCommand, TeamResult> handler,
        HttpResponse response,
        CancellationToken cancellationToken) =>
        Answer(
            await handler.HandleAsync(new CreateTeamCommand(tenants.RequiredCompany(), SessionFacts.User(principal), request.Name), cancellationToken),
            response,
            created: true);

    private static async Task<IResult> RenameAsync(
        Guid id,
        RenameTeamRequest request,
        HttpRequest httpRequest,
        ClaimsPrincipal principal,
        ITenantContext tenants,
        ICommandHandler<RenameTeamCommand, TeamResult> handler,
        HttpResponse response,
        CancellationToken cancellationToken)
    {
        if (EntityTags.ExpectedVersion(httpRequest) is not { } expectedVersion)
        {
            return Problems.PreconditionRequired();
        }

        var command = new RenameTeamCommand(tenants.RequiredCompany(), SessionFacts.User(principal), new TeamId(id), request.Name, expectedVersion);
        return Answer(await handler.HandleAsync(command, cancellationToken), response, created: false);
    }

    private static async Task<IResult> SetManagersAsync(
        Guid id,
        TeamManagersRequest request,
        HttpRequest httpRequest,
        ClaimsPrincipal principal,
        ITenantContext tenants,
        ICommandHandler<SetTeamManagersCommand, TeamResult> handler,
        HttpResponse response,
        CancellationToken cancellationToken)
    {
        if (EntityTags.ExpectedVersion(httpRequest) is not { } expectedVersion)
        {
            return Problems.PreconditionRequired();
        }

        var command = new SetTeamManagersCommand(tenants.RequiredCompany(), SessionFacts.User(principal), new TeamId(id), request.EmployeeIds, expectedVersion);
        return Answer(await handler.HandleAsync(command, cancellationToken), response, created: false);
    }

    private static IResult Answer(TeamResult result, HttpResponse response, bool created)
    {
        if (result is TeamAnswered { Team: var team })
        {
            EntityTags.Write(response, team.Version);
        }

        return result switch
        {
            TeamAnswered answered when created => TypedResults.Created((string?)null, Response(answered.Team)),
            TeamAnswered answered => TypedResults.Ok(Response(answered.Team)),
            TeamRejected rejected => Problems.InvalidField(rejected.Field, "This value is missing or not allowed."),
            TeamNameTaken => Problems.Of(StatusCodes.Status409Conflict, "team-name-taken", "Another team has this name."),
            TeamStale => Problems.StaleVersion(),
            TeamNotFound => Problems.NotFound("No such team."),
            TeamEmployeeNotFound => Problems.NotFound("No such employee."),
            TeamEmployeeInactive => Problems.Of(StatusCodes.Status409Conflict, "employee-inactive", "A deactivated employee cannot manage a team."),
        };
    }

    private static TeamResponse Response(TeamView team) =>
        new(team.Id.Value, team.Name, [.. team.Managers.Select(manager => manager.Value)], team.Version);
}
