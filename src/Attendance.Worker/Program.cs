using Attendance.Infrastructure.Jobs;
using Attendance.ServiceDefaults;
using Attendance.Worker;

const string WorkerConnectionName = "attendance-worker";

var builder = Host.CreateApplicationBuilder(args);

builder.AddServiceDefaults();
builder.AddRedisClient("redis", configureOptions: options => options.AbortOnConnectFail = false);
builder.Services
    .AddJobs(builder.Configuration.GetConnectionString(WorkerConnectionName) ?? throw new InvalidOperationException($"ConnectionStrings:{WorkerConnectionName} is missing."))
    .AddRedisJobLock();
builder.Services.AddOptions<JobOptions>().Bind(builder.Configuration.GetSection(JobOptions.SectionName));
builder.Services.AddHostedService<JobScheduler>();

await builder.Build().RunAsync();
