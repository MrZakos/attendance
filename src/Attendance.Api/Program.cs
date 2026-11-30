using Asp.Versioning;
using Attendance.Infrastructure.Persistence;
using Attendance.ServiceDefaults;
using Scalar.AspNetCore;

const string VersionOneDocument = "v1";
const string DatabaseConnectionName = "attendance-api";

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.Services.AddPersistence(builder.Configuration.GetConnectionString(DatabaseConnectionName)
    ?? throw new InvalidOperationException($"ConnectionStrings:{DatabaseConnectionName} is missing."));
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

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

app.MapDefaultEndpoints();

await app.RunAsync();
