using System.Security.Claims;
using Attendance.Api.Auth;
using Attendance.Application.Company;
using Attendance.Application.Company.GetSettings;
using Attendance.Application.Company.UpdateSettings;
using Attendance.Application.Messaging;
using Attendance.Application.Tenancy;
using Attendance.Domain.Identity;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Attendance.Api.Company;

public static class CompanySettingsEndpoints
{
    public static RouteGroupBuilder MapCompanyEndpoints(this RouteGroupBuilder api)
    {
        ArgumentNullException.ThrowIfNull(api);

        var company = api.MapGroup("/company").RequireAuthorization(Policies.CompanyAdmin).WithTags("Company");
        company.MapGet("/settings", GetAsync).Produces<CompanySettingsResponse>().ProducesProblem(StatusCodes.Status404NotFound);
        company.MapPatch("/settings", UpdateAsync)
            .Produces<CompanySettingsResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired);
        return api;
    }

    private static async Task<IResult> GetAsync(
        ITenantContext tenants,
        IQueryHandler<GetCompanySettingsQuery, CompanySettingsView?> handler,
        HttpResponse response,
        CancellationToken cancellationToken)
    {
        if (await handler.HandleAsync(new GetCompanySettingsQuery(Current(tenants)), cancellationToken) is not { } settings)
        {
            return NotFound();
        }

        return Present(settings, response);
    }

    private static async Task<IResult> UpdateAsync(
        UpdateSettingsRequest request,
        HttpRequest httpRequest,
        HttpResponse response,
        ITenantContext tenants,
        ClaimsPrincipal principal,
        ICommandHandler<UpdateCompanySettingsCommand, UpdateSettingsResult> handler,
        CancellationToken cancellationToken)
    {
        var ifMatch = httpRequest.Headers.IfMatch.ToString();
        if (string.IsNullOrWhiteSpace(ifMatch))
        {
            return Problems.Of(StatusCodes.Status428PreconditionRequired, "precondition-required", "Send the settings' ETag in If-Match.");
        }

        var result = await handler.HandleAsync(
            new UpdateCompanySettingsCommand(
                Current(tenants),
                ifMatch.Trim().Trim('"'),
                request.MissingClockOutLimitHours is { } hours ? TimeSpan.FromHours(hours) : null,
                request.RetentionYears,
                request.RequireEmployeeMfa,
                new UserId(Guid.Parse(principal.FindFirstValue(ClaimTypes.NameIdentifier) ?? throw new InvalidOperationException("The session has no user.")))),
            cancellationToken);

        return result switch
        {
            CompanySettingsUpdated updated => Present(updated.Settings, response),
            CompanySettingsStale => Problems.Of(StatusCodes.Status412PreconditionFailed, "stale-version", "The settings changed since they were read."),
            CompanySettingsMissing => NotFound(),
            CompanySettingsRejected rejected => Problems.InvalidField(rejected.Field, "This value is out of range."),
        };
    }

    private static TenantId Current(ITenantContext tenants) =>
        tenants.TenantId ?? throw new InvalidOperationException("No company is set for this request.");

    private static Ok<CompanySettingsResponse> Present(CompanySettingsView settings, HttpResponse response)
    {
        response.Headers.ETag = $"\"{settings.Version}\"";
        return TypedResults.Ok(new CompanySettingsResponse(settings.MissingClockOutLimit.TotalHours, settings.RetentionYears, settings.RequireEmployeeMfa));
    }

    private static IResult NotFound() => Problems.Of(StatusCodes.Status404NotFound, "not-found", "No such company.");
}
