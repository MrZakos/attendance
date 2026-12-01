using Asp.Versioning;
using Attendance.Api.Auth;
using Attendance.Api.Company;
using Attendance.Api.Platform;
using Attendance.Application;
using Attendance.Infrastructure;
using Attendance.ServiceDefaults;
using Scalar.AspNetCore;

const string VersionOneDocument = "v1";
const string DatabaseConnectionName = "attendance-api";

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
var identity = builder.Services.AddInfrastructure(builder.Configuration.GetConnectionString(DatabaseConnectionName)
    ?? throw new InvalidOperationException($"ConnectionStrings:{DatabaseConnectionName} is missing."));
builder.Services.AddApplication();
builder.AddAttendanceAuth(identity);
builder.Services.AddProblemDetails();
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

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();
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
app.MapDefaultEndpoints();

await app.RunAsync();
