using System.Diagnostics;
using Aspire.Hosting.Azure;
using Aspire.Hosting.Pipelines;
using Azure;
using Azure.Core;
using Azure.ResourceManager;
using Azure.ResourceManager.AppContainers;
using Azure.ResourceManager.AppContainers.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Attendance.AppHost;

internal static partial class MigrationsJob
{
    public const string StepName = "run-migrations";
    public const string EnvironmentIdOutput = "AZURE_CONTAINER_APPS_ENVIRONMENT_ID";
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan LongestWait = TimeSpan.FromMinutes(65);

    public static void OrderBefore(PipelineConfigurationContext context, IComputeEnvironmentResource environment, IResource job, params IResource[] apps)
    {
        if (job.GetDeploymentTargetAnnotation(environment) is null)
        {
            return;
        }

        var run = context.Steps.Single(step => string.Equals(step.Name, StepName, StringComparison.Ordinal));
        var jobSteps = ProvisionStepsOf(context, environment, job);
        if (jobSteps.Count == 0)
        {
            throw new InvalidOperationException($"No provisioning step was found for {job.Name}, so migrations cannot run before the apps.");
        }

        var ownModules = $"provision-{job.Name}-";
        var prerequisites = context.Steps
            .Where(step => step.Tags.Contains(WellKnownPipelineTags.ProvisionInfrastructure) && step.Name.StartsWith(ownModules, StringComparison.Ordinal))
            .Concat(context.GetSteps(environment, WellKnownPipelineTags.ProvisionInfrastructure))
            .Concat(jobSteps);
        foreach (var step in prerequisites)
        {
            run.DependsOn(step);
        }

        foreach (var app in apps)
        {
            ProvisionStepsOf(context, environment, app).DependsOn(run);
        }
    }

    public static async Task RunAsync(PipelineStepContext context, BicepOutputReference environmentId, string jobName)
    {
        var cancellationToken = context.CancellationToken;
        var environment = new ResourceIdentifier(await environmentId.GetValueAsync(cancellationToken)
            ?? throw new InvalidOperationException($"The Container Apps environment has no {EnvironmentIdOutput} output yet."));
        var credential = context.Services.GetRequiredService<ITokenCredentialProvider>().TokenCredential;
        var arm = new ArmClient(credential, environment.SubscriptionId);
        var job = arm.GetContainerAppJobResource(
            ContainerAppJobResource.CreateResourceIdentifier(environment.SubscriptionId, environment.ResourceGroupName, jobName));

        await foreach (var earlier in job.GetContainerAppJobExecutions().GetAllAsync(cancellationToken: cancellationToken))
        {
            if (IsUnderWay(earlier.Data.Status))
            {
                throw new InvalidOperationException(
                    $"The {jobName} job's execution {earlier.Data.Name} is still {earlier.Data.Status}; wait for it to end, or stop it, before deploying again.");
            }
        }

        var started = await job.StartAsync(WaitUntil.Completed, cancellationToken: cancellationToken);
        var execution = started.Value.Name;
        LogStarted(context.Logger, jobName, execution);

        try
        {
            await WaitForAsync(context.Logger, job, jobName, execution, cancellationToken);
        }
        catch (Exception exception) when (exception is OperationCanceledException or TimeoutException)
        {
            await StopAsync(context.Logger, job, jobName, execution);
            throw;
        }
    }

    private static async Task WaitForAsync(ILogger logger, ContainerAppJobResource job, string jobName, string execution, CancellationToken cancellationToken)
    {
        var waited = Stopwatch.StartNew();
        while (true)
        {
            var status = (await job.GetContainerAppJobExecutionAsync(execution, cancellationToken)).Value.Data.Status;
            if (status == JobExecutionRunningState.Succeeded)
            {
                LogSucceeded(logger, jobName, execution);
                return;
            }

            if (status == JobExecutionRunningState.Failed || status == JobExecutionRunningState.Stopped || status == JobExecutionRunningState.Degraded)
            {
                throw new InvalidOperationException($"The {jobName} job's execution {execution} ended {status}; the API and the worker keep their previous images.");
            }

            if (waited.Elapsed > LongestWait)
            {
                throw new TimeoutException($"The {jobName} job's execution {execution} is still {status} after {LongestWait.TotalMinutes} minutes.");
            }

            await Task.Delay(PollInterval, cancellationToken);
        }
    }

    private static async Task StopAsync(ILogger logger, ContainerAppJobResource job, string jobName, string execution)
    {
        try
        {
            var running = (await job.GetContainerAppJobExecutionAsync(execution, CancellationToken.None)).Value;
            await running.StopExecutionJobAsync(WaitUntil.Started, CancellationToken.None);
            LogStopped(logger, jobName, execution);
        }
        catch (RequestFailedException exception)
        {
            LogStopFailed(logger, exception, jobName, execution);
        }
    }

    private static bool IsUnderWay(JobExecutionRunningState? status) =>
        status == JobExecutionRunningState.Running || status == JobExecutionRunningState.Processing;

    private static List<PipelineStep> ProvisionStepsOf(PipelineConfigurationContext context, IComputeEnvironmentResource environment, IResource resource) =>
        resource.GetDeploymentTargetAnnotation(environment)?.DeploymentTarget is { } target
            ? [.. context.GetSteps(target, WellKnownPipelineTags.ProvisionInfrastructure)]
            : [];

    [LoggerMessage(Level = LogLevel.Information, Message = "Started the {Job} job as execution {Execution}")]
    private static partial void LogStarted(ILogger logger, string job, string execution);

    [LoggerMessage(Level = LogLevel.Information, Message = "The {Job} job's execution {Execution} succeeded")]
    private static partial void LogSucceeded(ILogger logger, string job, string execution);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Stopped the {Job} job's execution {Execution}, because the deploy stopped waiting for it")]
    private static partial void LogStopped(ILogger logger, string job, string execution);

    [LoggerMessage(Level = LogLevel.Error, Message = "Could not stop the {Job} job's execution {Execution}; stop it before deploying again")]
    private static partial void LogStopFailed(ILogger logger, Exception exception, string job, string execution);
}
