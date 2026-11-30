var builder = DistributedApplication.CreateBuilder(args);

var database = builder.AddAzureSqlServer("sql")
    .RunAsContainer()
    .AddDatabase("attendance");

IResourceBuilder<IResourceWithConnectionString> redis = builder.ExecutionContext.IsPublishMode
    ? builder.AddConnectionString("redis")
    : builder.AddRedis("redis");

builder.AddDotnetProject("api", "../Attendance.Api/Attendance.Api.csproj")
    .WithReference(database)
    .WaitFor(database)
    .WithHttpHealthCheck("/health")
    .WithExternalHttpEndpoints();

builder.AddDotnetProject("worker", "../Attendance.Worker/Attendance.Worker.csproj")
    .WithReference(database)
    .WithReference(redis)
    .WaitFor(database)
    .WaitFor(redis);

await builder.Build().RunAsync();
