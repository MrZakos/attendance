using System.Security.Claims;
using Attendance.Api.Auth;
using Attendance.Application.Companies;
using Attendance.Application.Messaging;
using Attendance.Application.Platform;
using Attendance.Application.Platform.AddCompanyAdmin;
using Attendance.Application.Platform.ChangeCompanyStatus;
using Attendance.Application.Platform.CreateCompany;
using Attendance.Application.Platform.ListCompanies;
using Attendance.Domain.Identity;
using Attendance.Domain.Tenants;

namespace Attendance.Api.Platform;

public static class PlatformEndpoints
{
    public static RouteGroupBuilder MapPlatformEndpoints(this RouteGroupBuilder api)
    {
        ArgumentNullException.ThrowIfNull(api);

        var platform = api.MapGroup("/platform").RequireAuthorization(Policies.Operator).WithTags("Platform");
        platform.MapGet("/tenants", ListAsync).Produces<CompanyListItemResponse[]>();
        platform.MapPost("/tenants", CreateAsync)
            .Produces<CompanyCreatedResponse>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict);
        platform.MapPost("/tenants/{id:guid}/admins", AddAdminAsync)
            .Produces<CompanyAdminResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
        platform.MapPost("/tenants/{id:guid}/suspend", SuspendAsync).Produces(StatusCodes.Status204NoContent).ProducesProblem(StatusCodes.Status404NotFound);
        platform.MapPost("/tenants/{id:guid}/resume", ResumeAsync).Produces(StatusCodes.Status204NoContent).ProducesProblem(StatusCodes.Status404NotFound);
        return api;
    }

    private static async Task<Microsoft.AspNetCore.Http.HttpResults.Ok<CompanyListItemResponse[]>> ListAsync(
        IQueryHandler<ListCompaniesQuery, IReadOnlyList<CompanyListing>> handler,
        CancellationToken cancellationToken)
    {
        var companies = await handler.HandleAsync(new ListCompaniesQuery(), cancellationToken);
        return TypedResults.Ok(companies.Select(company => new CompanyListItemResponse(company.Id.Value, company.Code, company.Name, company.Status, company.TimeZoneId)).ToArray());
    }

    private static async Task<IResult> CreateAsync(
        CreateCompanyRequest request,
        ClaimsPrincipal principal,
        ICommandHandler<CreateCompanyCommand, PlatformResult> handler,
        CancellationToken cancellationToken) =>
        Answer(await handler.HandleAsync(new CreateCompanyCommand(request.Name ?? string.Empty, request.Code ?? string.Empty, request.TimeZoneId, Operator(principal)), cancellationToken));

    private static async Task<IResult> AddAdminAsync(
        Guid id,
        AddAdminRequest request,
        ClaimsPrincipal principal,
        HttpResponse response,
        ICommandHandler<AddCompanyAdminCommand, PlatformResult> handler,
        CancellationToken cancellationToken)
    {
        response.Headers.CacheControl = "no-store";
        return Answer(await handler.HandleAsync(
            new AddCompanyAdminCommand(new TenantId(id), request.LocalName ?? string.Empty, request.DisplayName ?? string.Empty, Operator(principal)),
            cancellationToken));
    }

    private static async Task<IResult> SuspendAsync(
        Guid id,
        ClaimsPrincipal principal,
        ICommandHandler<ChangeCompanyStatusCommand, PlatformResult> handler,
        CancellationToken cancellationToken) =>
        Answer(await handler.HandleAsync(new ChangeCompanyStatusCommand(new TenantId(id), TenantStatus.Suspended, Operator(principal)), cancellationToken));

    private static async Task<IResult> ResumeAsync(
        Guid id,
        ClaimsPrincipal principal,
        ICommandHandler<ChangeCompanyStatusCommand, PlatformResult> handler,
        CancellationToken cancellationToken) =>
        Answer(await handler.HandleAsync(new ChangeCompanyStatusCommand(new TenantId(id), TenantStatus.Active, Operator(principal)), cancellationToken));

    private static UserId Operator(ClaimsPrincipal principal) =>
        new(Guid.Parse(principal.FindFirstValue(ClaimTypes.NameIdentifier) ?? throw new InvalidOperationException("The session has no user.")));

    private static IResult Answer(PlatformResult result) => result switch
    {
        CompanyCreated created => TypedResults.Created($"/api/v1/platform/tenants/{created.Company.Value}", new CompanyCreatedResponse(created.Company.Value)),
        CompanyAdminAdded added => TypedResults.Ok(new CompanyAdminResponse(added.Admin.Value, added.SignInName, added.ActivationCode.Code, added.ActivationCode.ExpiresAt)),
        CompanyStatusChanged => TypedResults.NoContent(),
        CompanyNotFound => Problems.Of(StatusCodes.Status404NotFound, "not-found", "No such company."),
        CompanyCodeTaken => Problems.Of(StatusCodes.Status409Conflict, "company-code-taken", "Another company uses this code."),
        CompanyHasAdmin => Problems.Of(StatusCodes.Status409Conflict, "company-has-admin", "The company already has an activated admin."),
        SignInNameTaken => Problems.Of(StatusCodes.Status409Conflict, "sign-in-name-taken", "This sign-in name is taken."),
        PlatformRequestRejected rejected => Problems.InvalidField(rejected.Field, "This value is not valid."),
    };
}
