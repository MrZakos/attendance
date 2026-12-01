using System.Security.Claims;
using Attendance.Api.Auth;
using Attendance.Application.Employees.AddEmployee;
using Attendance.Application.Messaging;
using Attendance.Application.Tenancy;

namespace Attendance.Api.Employees;

public static class EmployeeEndpoints
{
    public static RouteGroupBuilder MapEmployeeEndpoints(this RouteGroupBuilder api)
    {
        ArgumentNullException.ThrowIfNull(api);

        var employees = api.MapGroup("/employees").RequireAuthorization(Policies.CompanyAdmin).WithTags("Employees");
        employees.MapPost("/", AddAsync)
            .Produces<EmployeeAddedResponse>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
        return api;
    }

    private static async Task<IResult> AddAsync(
        AddEmployeeRequest request,
        ClaimsPrincipal principal,
        ITenantContext tenants,
        ICommandHandler<AddEmployeeCommand, AddEmployeeResult> handler,
        HttpResponse response,
        CancellationToken cancellationToken)
    {
        response.Headers.CacheControl = "no-store";
        var company = tenants.TenantId ?? throw new InvalidOperationException("The request has no company.");
        var result = await handler.HandleAsync(
            new AddEmployeeCommand(company, SessionFacts.User(principal), request.PersonnelNumber, request.DisplayName, request.LocalName, request.TeamId),
            cancellationToken);
        return result switch
        {
            EmployeeAdded added => TypedResults.Created(
                (string?)null,
                new EmployeeAddedResponse(
                    added.Employee.Value,
                    added.PersonnelNumber,
                    added.DisplayName,
                    added.SignInName,
                    added.ActivationCode.Code,
                    added.ActivationCode.ExpiresAt)),
            EmployeeRejected rejected => Problems.InvalidField(rejected.Field, "This value is missing or not allowed."),
            EmployeePersonnelNumberTaken => Problems.Of(StatusCodes.Status409Conflict, "personnel-number-taken", "Another employee has this personnel number."),
            EmployeeSignInNameTaken => Problems.Of(StatusCodes.Status409Conflict, "sign-in-name-taken", "This sign-in name belongs to another account."),
            EmployeeCompanyMissing => Problems.NotFound("The company was not found."),
            EmployeeTeamMissing => Problems.NotFound("No such team."),
            EmployeeCompanyInactive => Problems.CompanySuspended(),
        };
    }
}
