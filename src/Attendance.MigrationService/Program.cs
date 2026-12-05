using Attendance.MigrationService;
using Attendance.ServiceDefaults;

var builder = Host.CreateApplicationBuilder(args);

builder.AddServiceDefaults();
builder.Services.AddDatabaseMigration(builder.Configuration, builder.Environment);

using var host = builder.Build();
await host.StartAsync();

var stopping = host.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping;
bool migrated;
await using (var scope = host.Services.CreateAsyncScope())
{
    migrated = await scope.ServiceProvider.GetRequiredService<DatabaseMigrator>().RunAsync(stopping);
}

await host.StopAsync(CancellationToken.None);
return migrated ? 0 : 1;
