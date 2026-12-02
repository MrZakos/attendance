using System.Security.Claims;
using System.Text;
using Attendance.Api.Auth;
using Attendance.Application.Employees;
using Attendance.Application.Employees.AddEmployee;
using Attendance.Application.Employees.DeactivateEmployee;
using Attendance.Application.Employees.EditEmployee;
using Attendance.Application.Employees.ExportEmployeeData;
using Attendance.Application.Employees.GetEmployee;
using Attendance.Application.Employees.ImportEmployees;
using Attendance.Application.Employees.ListEmployees;
using Attendance.Application.Employees.ReactivateEmployee;
using Attendance.Application.Employees.ResetEmployeePassword;
using Attendance.Application.Employees.ResetEmployeeSecondFactor;
using Attendance.Application.Messaging;
using Attendance.Application.Tenancy;
using Attendance.Domain.Employees;
using Attendance.Domain.Identity;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Net.Http.Headers;

namespace Attendance.Api.Employees;

public static class EmployeeEndpoints
{
    public const long LargestImport = 1024 * 1024;
    private const string CsvMediaType = "text/csv";
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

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
        employees.MapPost("/import", ImportAsync)
            .Accepts<string>(CsvMediaType)
            .Produces<EmployeeImportResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status413PayloadTooLarge)
            .ProducesProblem(StatusCodes.Status415UnsupportedMediaType)
            .WithMetadata(new BodySizeLimit(LargestImport));
        employees.MapGet("/", ListAsync)
            .Produces<EmployeePageResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound);
        employees.MapGet("/{id:guid}", GetAsync)
            .Produces<EmployeeResponse>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .AddOpenApiOperationTransformer(EntityTags.DocumentAnswer);
        employees.MapGet("/{id:guid}/data-export", ExportDataAsync)
            .Produces<EmployeeDataExportResponse>(StatusCodes.Status200OK, DataExportViews.MediaType)
            .ProducesProblem(StatusCodes.Status404NotFound);
        employees.MapPut("/{id:guid}", EditAsync)
            .AddOpenApiOperationTransformer(EntityTags.Document)
            .Produces<EmployeeResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired);
        employees.MapPost("/{id:guid}/deactivate", DeactivateAsync)
            .AddOpenApiOperationTransformer(EntityTags.DocumentAnswer)
            .Produces<EmployeeResponse>()
            .ProducesProblem(StatusCodes.Status404NotFound);
        employees.MapPost("/{id:guid}/reactivate", ReactivateAsync)
            .AddOpenApiOperationTransformer(EntityTags.DocumentAnswer)
            .Produces<EmployeeResponse>()
            .ProducesProblem(StatusCodes.Status404NotFound);
        employees.MapPost("/{id:guid}/activation-code", ResetPasswordAsync)
            .Produces<ActivationCodeResponse>()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
        employees.MapPost("/{id:guid}/second-factor/reset", ResetSecondFactorAsync)
            .AddOpenApiOperationTransformer(EntityTags.DocumentAnswer)
            .Produces<EmployeeResponse>()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
        return api;
    }

    private static async Task<IResult> ImportAsync(
        HttpRequest request,
        ClaimsPrincipal principal,
        ITenantContext tenants,
        ICommandHandler<ImportEmployeesCommand, EmployeeImportResult> handler,
        HttpResponse response,
        CancellationToken cancellationToken)
    {
        response.Headers.CacheControl = "no-store";
        if (!MediaTypeHeaderValue.TryParse(request.ContentType, out var type)
            || !string.Equals(type.MediaType.Value, CsvMediaType, StringComparison.OrdinalIgnoreCase))
        {
            return Problems.Of(StatusCodes.Status415UnsupportedMediaType, "unsupported-media-type", "Send the file as text/csv.");
        }

        string csv;
        try
        {
            using var reader = new StreamReader(request.Body, StrictUtf8, detectEncodingFromByteOrderMarks: false);
            csv = await reader.ReadToEndAsync(cancellationToken);
        }
        catch (DecoderFallbackException)
        {
            return Problems.Of(StatusCodes.Status400BadRequest, "csv-not-utf8", "The file must be UTF-8.");
        }
        catch (BadHttpRequestException exception) when (exception.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            return Problems.Of(StatusCodes.Status413PayloadTooLarge, ProblemCodes.For(exception.StatusCode), "The file is larger than 1 MB.");
        }

        var command = new ImportEmployeesCommand(tenants.RequiredCompany(), SessionFacts.User(principal), csv);
        return await handler.HandleAsync(command, cancellationToken) switch
        {
            EmployeesImported imported => TypedResults.Ok(new EmployeeImportResponse([.. imported.Rows.Select(ImportedRow)])),
            EmployeeImportRejected rejected => ImportRejected(rejected),
            EmployeeImportCompanyMissing => Problems.NotFound("The company was not found."),
            EmployeeImportCompanyInactive => Problems.CompanySuspended(),
        };
    }

    private static EmployeeImportRowResponse ImportedRow(ImportedRow row) =>
        new(
            row.Line,
            row.PersonnelNumber,
            row.SignInName,
            row.Outcome,
            row.Employee?.Value,
            row.ActivationCode?.Code,
            row.ActivationCode?.ExpiresAt,
            row.Problem);

    private static Microsoft.AspNetCore.Http.HttpResults.ValidationProblem ImportRejected(EmployeeImportRejected rejected) =>
        TypedResults.ValidationProblem(
            rejected.Problems
                .GroupBy(problem => $"line {problem.Line}: {problem.Field}", StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => group.Select(problem => problem.Code).ToArray(), StringComparer.Ordinal),
            title: "Nothing was imported. Fix every listed line and send the file again.",
            extensions: new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                [Problems.CodeExtension] = "import-rejected",
                ["unknownTeams"] = rejected.UnknownTeams.ToArray(),
            });

    private static async Task<IResult> ListAsync(
        Guid? teamId,
        EmployeeStatus? status,
        string? after,
        int? limit,
        ITenantContext tenants,
        IQueryHandler<ListEmployeesQuery, ListEmployeesResult> handler,
        CancellationToken cancellationToken) =>
        await handler.HandleAsync(new ListEmployeesQuery(tenants.RequiredCompany(), teamId, status, after, limit), cancellationToken) switch
        {
            EmployeesListed listed => TypedResults.Ok(new EmployeePageResponse([.. listed.Page.Items.Select(Response)], listed.Page.Next)),
            EmployeeListRejected rejected => Problems.InvalidField(rejected.Field, "This value is missing or not allowed."),
            EmployeeListTeamMissing => Problems.NotFound("No such team."),
        };

    private static async Task<IResult> GetAsync(
        Guid id,
        ITenantContext tenants,
        IQueryHandler<GetEmployeeQuery, EmployeeView?> handler,
        HttpResponse response,
        CancellationToken cancellationToken) =>
        Answer(
            await handler.HandleAsync(new GetEmployeeQuery(tenants.RequiredCompany(), new EmployeeId(id)), cancellationToken) is { } employee
                ? new EmployeeAnswered(employee)
                : new EmployeeNotFound(),
            response);

    private static async Task<IResult> ExportDataAsync(
        Guid id,
        ClaimsPrincipal principal,
        ITenantContext tenants,
        ICommandHandler<ExportEmployeeDataCommand, EmployeeDataExportResult> handler,
        HttpResponse response,
        CancellationToken cancellationToken) =>
        await handler.HandleAsync(new ExportEmployeeDataCommand(tenants.RequiredCompany(), SessionFacts.User(principal), new EmployeeId(id)), cancellationToken) switch
        {
            EmployeeDataExported exported => DataExportFile(exported.Export, response),
            EmployeeDataExportNotFound => Problems.NotFound("No such employee."),
        };

    private static FileContentHttpResult DataExportFile(EmployeeDataExport export, HttpResponse response)
    {
        response.Headers.CacheControl = "no-store";
        return TypedResults.File(DataExportViews.Json(export), DataExportViews.MediaType, DataExportViews.FileName(export.Employee.PersonnelNumber, export.ExportedOn));
    }

    private static async Task<IResult> EditAsync(
        Guid id,
        EditEmployeeRequest request,
        HttpRequest httpRequest,
        ClaimsPrincipal principal,
        ITenantContext tenants,
        ICommandHandler<EditEmployeeCommand, EmployeeResult> handler,
        HttpResponse response,
        CancellationToken cancellationToken)
    {
        if (EntityTags.ExpectedVersion(httpRequest) is not { } expectedVersion)
        {
            return Problems.PreconditionRequired();
        }

        var command = new EditEmployeeCommand(
            tenants.RequiredCompany(),
            SessionFacts.User(principal),
            new EmployeeId(id),
            request.DisplayName,
            request.TeamId,
            expectedVersion);
        return Answer(await handler.HandleAsync(command, cancellationToken), response);
    }

    private static async Task<IResult> DeactivateAsync(
        Guid id,
        ClaimsPrincipal principal,
        ITenantContext tenants,
        ICommandHandler<DeactivateEmployeeCommand, EmployeeResult> handler,
        HttpResponse response,
        CancellationToken cancellationToken) =>
        Answer(
            await handler.HandleAsync(new DeactivateEmployeeCommand(tenants.RequiredCompany(), SessionFacts.User(principal), new EmployeeId(id)), cancellationToken),
            response);

    private static async Task<IResult> ReactivateAsync(
        Guid id,
        ClaimsPrincipal principal,
        ITenantContext tenants,
        ICommandHandler<ReactivateEmployeeCommand, EmployeeResult> handler,
        HttpResponse response,
        CancellationToken cancellationToken) =>
        Answer(
            await handler.HandleAsync(new ReactivateEmployeeCommand(tenants.RequiredCompany(), SessionFacts.User(principal), new EmployeeId(id)), cancellationToken),
            response);

    private static async Task<IResult> ResetPasswordAsync(
        Guid id,
        ClaimsPrincipal principal,
        ITenantContext tenants,
        FreshSignIn freshSignIn,
        ICommandHandler<ResetEmployeePasswordCommand, EmployeeResult> handler,
        HttpResponse response,
        CancellationToken cancellationToken)
    {
        response.Headers.CacheControl = "no-store";
        if (!await freshSignIn.AllowsAsync(principal))
        {
            return Problems.ReauthenticationRequired();
        }

        var command = new ResetEmployeePasswordCommand(tenants.RequiredCompany(), SessionFacts.User(principal), new EmployeeId(id));
        return Answer(await handler.HandleAsync(command, cancellationToken), response);
    }

    private static async Task<IResult> ResetSecondFactorAsync(
        Guid id,
        ClaimsPrincipal principal,
        ITenantContext tenants,
        FreshSignIn freshSignIn,
        ICommandHandler<ResetEmployeeSecondFactorCommand, EmployeeResult> handler,
        HttpResponse response,
        CancellationToken cancellationToken)
    {
        if (!await freshSignIn.AllowsAsync(principal))
        {
            return Problems.ReauthenticationRequired();
        }

        var command = new ResetEmployeeSecondFactorCommand(tenants.RequiredCompany(), SessionFacts.User(principal), new EmployeeId(id));
        return Answer(await handler.HandleAsync(command, cancellationToken), response);
    }

    private static IResult Answer(EmployeeResult result, HttpResponse response)
    {
        if (result is EmployeeAnswered { Employee: var employee })
        {
            EntityTags.Write(response, employee.Version);
        }

        return result switch
        {
            EmployeeAnswered answered => TypedResults.Ok(Response(answered.Employee)),
            EmployeePasswordReset reset => TypedResults.Ok(new ActivationCodeResponse(
                reset.Employee.Value,
                reset.SignInName,
                reset.ActivationCode.Code,
                reset.ActivationCode.ExpiresAt)),
            EmployeeInactive => Problems.Of(StatusCodes.Status409Conflict, "employee-inactive", "Reactivate the employee first."),
            EmployeeInvalid invalid => Problems.InvalidField(invalid.Field, "This value is missing or not allowed."),
            EmployeeNotFound => Problems.NotFound("No such employee."),
            EmployeeStale => Problems.StaleVersion(),
            EmployeeTeamNotFound => Problems.NotFound("No such team."),
        };
    }

    private static EmployeeResponse Response(EmployeeView employee) =>
        new(
            employee.Id.Value,
            employee.PersonnelNumber,
            employee.DisplayName,
            employee.SignInName,
            employee.Team?.Value,
            employee.Status,
            employee.Activated,
            employee.AccountActive,
            employee.Version);

    private static async Task<IResult> AddAsync(
        AddEmployeeRequest request,
        ClaimsPrincipal principal,
        ITenantContext tenants,
        ICommandHandler<AddEmployeeCommand, AddEmployeeResult> handler,
        HttpResponse response,
        CancellationToken cancellationToken)
    {
        response.Headers.CacheControl = "no-store";
        var company = tenants.RequiredCompany();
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
