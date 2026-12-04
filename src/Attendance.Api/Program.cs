using System.Text.Json.Serialization;
using Asp.Versioning;
using Attendance.Api;
using Attendance.Api.Audit;
using Attendance.Api.Auth;
using Attendance.Api.Clocking;
using Attendance.Api.Company;
using Attendance.Api.Employees;
using Attendance.Api.Json;
using Attendance.Api.OpenApi;
using Attendance.Api.Payroll;
using Attendance.Api.Platform;
using Attendance.Api.RateLimiting;
using Attendance.Api.Shifts;
using Attendance.Api.Teams;
using Attendance.Api.WebApp;
using Attendance.Application;
using Attendance.Application.Clocking;
using Attendance.Infrastructure;
using Attendance.Infrastructure.Demo;
using Attendance.Infrastructure.TimeSources;
using Attendance.ServiceDefaults;
using Microsoft.AspNetCore.OpenApi;
using Scalar.AspNetCore;

const string VersionOneDocument = "v1";
const string DatabaseConnectionName = "attendance-api";

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
var identity = builder.Services.AddInfrastructure(builder.Configuration.GetConnectionString(DatabaseConnectionName)
    ?? throw new InvalidOperationException($"ConnectionStrings:{DatabaseConnectionName} is missing."));
builder.Services.AddApplication();
builder.Services.AddTimeSources(builder.Configuration);
builder.Services.AddDemoOptions(builder.Configuration);
builder.AddAttendanceAuth(identity);
builder.Services.AddSingleton<IClockAnswers, JsonClockAnswers>();
builder.Services.AddWebApp();
builder.Services.AddApiRateLimits(builder.Configuration);
builder.Services.AddTrustedForwarding(builder.Configuration, "Gateway:TrustedNetworks", builder.Environment.IsDevelopment());
builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = ProblemCodes.AddDefault);
builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = false);
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.NumberHandling = JsonNumberHandling.Strict;
    options.SerializerOptions.TypeInfoResolverChain.Insert(0, ApiJsonContext.Default);
});
builder.Services
    .AddApiVersioning(options =>
    {
        options.DefaultApiVersion = new ApiVersion(1);
        options.ReportApiVersions = true;
        options.ApiVersionReader = new UrlSegmentApiVersionReader();
    })
    .AddApiExplorer(options =>
    {
        options.GroupNameFormat = "'v'VVV";
        options.SubstituteApiVersionInUrl = true;
    });
builder.Services.AddOpenApi(VersionOneDocument);
builder.Services.Configure<OpenApiOptions>(VersionOneDocument, options =>
{
    options.AddDocumentTransformer((document, _, _) =>
    {
        document.Servers?.Clear();
        return Task.CompletedTask;
    });
    options.AddSchemaTransformer(ProblemDocument.Schema);
    options.AddSchemaTransformer(AuthDocument.Schema);
    options.AddDocumentTransformer(ProblemDocument.RetryAfterHeaders);
});

var app = builder.Build();

app.UseForwardedHeaders();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseWebAppFiles();
app.UseAuthentication();
app.UseMiddleware<CompanySessionMiddleware>();
app.UseAuthorization();
app.UseRateLimiter();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();
    app.MapScalarApiReference().AllowAnonymous();
}

app.MapAuthEndpoints();
var versions = app.NewApiVersionSet().HasApiVersion(new ApiVersion(1)).ReportApiVersions().Build();
var api = app.MapGroup("/api/v{version:apiVersion}").WithApiVersionSet(versions).AddEndpointFilter<AntiforgeryFilter>();
api.MapPlatformEndpoints();
api.MapCompanyEndpoints();
api.MapEmployeeEndpoints();
api.MapTeamEndpoints();
api.MapClockingEndpoints();
api.MapShiftEndpoints();
api.MapAuditEndpoints();
api.MapPayrollEndpoints();
app.MapDefaultEndpoints();
app.MapWebApp();

await app.RunAsync();
