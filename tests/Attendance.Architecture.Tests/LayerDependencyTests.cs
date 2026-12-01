using System.Reflection;

namespace Attendance.Architecture.Tests;

public sealed class LayerDependencyTests
{
    private const string SolutionPrefix = "Attendance.";
    private const string DomainAssembly = "Attendance.Domain";
    private const string ApplicationAssembly = "Attendance.Application";
    private const string InfrastructureAssembly = "Attendance.Infrastructure";
    private static readonly string[] HostAssemblies = ["Attendance.Api", "Attendance.Gateway", "Attendance.Worker", "Attendance.MigrationService", "Attendance.AppHost"];
    private static readonly string[] FrameworksKeptOutOfApplication = ["Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore"];

    [Fact]
    public void DomainDependsOnNoOtherSolutionAssembly()
    {
        var references = ReferencedAssemblies(DomainAssembly);

        Assert.DoesNotContain(references, IsSolutionAssembly);
    }

    [Fact]
    public void DomainDependsOnlyOnNodaTimeBesidesTheBaseLibrary()
    {
        var references = ReferencedAssemblies(DomainAssembly);

        Assert.All(references, reference => Assert.True(
            reference.StartsWith("System", StringComparison.Ordinal) || reference is "NodaTime" or "netstandard",
            $"Domain references {reference}"));
    }

    [Fact]
    public void ApplicationDependsOnlyOnDomainAndOnNoInfrastructureFramework()
    {
        var references = ReferencedAssemblies(ApplicationAssembly);

        Assert.All(references.Where(IsSolutionAssembly), reference => Assert.Equal(DomainAssembly, reference));
        Assert.DoesNotContain(references, reference => FrameworksKeptOutOfApplication.Any(framework => reference.StartsWith(framework, StringComparison.Ordinal)));
    }

    [Fact]
    public void InfrastructureNeverDependsOnAHost()
    {
        var references = ReferencedAssemblies(InfrastructureAssembly);

        Assert.DoesNotContain(references, reference => HostAssemblies.Contains(reference, StringComparer.Ordinal));
    }

    private static bool IsSolutionAssembly(string assemblyName) => assemblyName.StartsWith(SolutionPrefix, StringComparison.Ordinal);

    private static string[] ReferencedAssemblies(string assemblyName) =>
        [.. Assembly.Load(new AssemblyName(assemblyName)).GetReferencedAssemblies().Select(reference => reference.Name ?? string.Empty)];
}
