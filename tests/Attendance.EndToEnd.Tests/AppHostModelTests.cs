using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Azure;
using Aspire.Hosting.JavaScript;
using Aspire.Hosting.Testing;
using Azure.Provisioning.KeyVault;

namespace Attendance.EndToEnd.Tests;

public sealed class AppHostModelTests
{
    private static readonly string[] PublishArguments = ["--operation", "publish"];
    private static readonly string[] Apps = ["migrations", "api", "gateway", "worker"];
    private static readonly string SecretsUser = KeyVaultBuiltInRole.KeyVaultSecretsUser.ToString();
    private static readonly string CryptoServiceEncryptionUser = KeyVaultBuiltInRole.KeyVaultCryptoServiceEncryptionUser.ToString();

    [Fact]
    public async Task TheWebDevServerRunsFromTheAppFolderOnItsPortUnlessSwitchedOff()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var standard = await DistributedApplicationTestingBuilder.CreateAsync<Projects.Attendance_AppHost>([], cancellationToken);
        await using var switchedOff = await DistributedApplicationTestingBuilder.CreateAsync<Projects.Attendance_AppHost>(["Web:DevServer=false"], cancellationToken);

        var web = standard.Resources.OfType<ViteAppResource>().ShouldHaveSingleItem();
        web.Name.ShouldBe("web");
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(web.WorkingDirectory)).ShouldBe(RepositoryFiles.PathOf("web", "attendance-web"), StringCompareShould.IgnoreCase);
        File.Exists(Path.Combine(web.WorkingDirectory, "package.json")).ShouldBeTrue();
        var endpoint = web.Annotations.OfType<EndpointAnnotation>().ShouldHaveSingleItem();
        endpoint.Port.ShouldBe(5173);
        endpoint.IsProxied.ShouldBeFalse();
        switchedOff.Resources.OfType<ViteAppResource>().ShouldBeEmpty();
    }

    [Fact]
    public async Task PublishedSecretsReachTheAppsOnlyAsKeyVaultReferences()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var builder = await DistributedApplicationTestingBuilder.CreateAsync<Projects.Attendance_AppHost>(PublishArguments, cancellationToken);
        var vault = builder.Resources.OfType<AzureKeyVaultResource>().ShouldHaveSingleItem();
        var environments = await EnvironmentsAsync(builder, cancellationToken);

        VaultSecretName(environments["migrations"], "Platform__Operator__ActivationCode", vault).ShouldBe("operator-activation-code");
        VaultSecretName(environments["api"], "ConnectionStrings__attendance-api", vault).ShouldBe("attendance-api");
        VaultSecretName(environments["worker"], "ConnectionStrings__attendance-worker", vault).ShouldBe("attendance-worker");
        VaultSecretName(environments["worker"], "ConnectionStrings__redis", vault).ShouldBe("redis");
        builder.Resources.OfType<AzureKeyVaultSecretResource>().Select(secret => secret.SecretName)
            .ShouldBe(["operator-activation-code", "attendance-api", "attendance-worker", "redis"], ignoreOrder: true);
        var secretValues = environments
            .SelectMany(app => app.Value.Where(variable => SecretParametersIn(variable.Value).Any()).Select(variable => $"{app.Key}: {variable.Key}"));
        secretValues.ShouldBeEmpty();
    }

    [Fact]
    public async Task EachPublishedAppGetsExactlyItsKeyVaultRolesAndTheGatewayNone()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var builder = await DistributedApplicationTestingBuilder.CreateAsync<Projects.Attendance_AppHost>(PublishArguments, cancellationToken);
        var vault = builder.Resources.OfType<AzureKeyVaultResource>().ShouldHaveSingleItem();
        var environments = await EnvironmentsAsync(builder, cancellationToken);

        RolesOn(builder, "migrations", vault).ShouldBe([SecretsUser]);
        RolesOn(builder, "api", vault).ShouldBe([SecretsUser, CryptoServiceEncryptionUser], ignoreOrder: true);
        RolesOn(builder, "worker", vault).ShouldBe([SecretsUser]);
        builder.Resources.Where(resource => resource.Annotations.OfType<RoleAssignmentAnnotation>().Any(roles => roles.Target == vault))
            .Select(resource => resource.Name)
            .ShouldBe(["migrations", "api", "worker"], ignoreOrder: true);
        environments["gateway"].Values.SelectMany(ValuesIn).ShouldNotContain(value => ReferencesVault(value, vault));
    }

    [Fact]
    public async Task ThePublishedApiTakesItsDataProtectionKeyFromTheKeyTemplate()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var builder = await DistributedApplicationTestingBuilder.CreateAsync<Projects.Attendance_AppHost>(PublishArguments, cancellationToken);
        var vault = builder.Resources.OfType<AzureKeyVaultResource>().ShouldHaveSingleItem();
        var environments = await EnvironmentsAsync(builder, cancellationToken);

        var keyId = environments["api"]["DataProtection__KeyVaultKeyId"].ShouldBeOfType<BicepOutputReference>();
        keyId.Name.ShouldBe("keyId");
        keyId.Resource.Name.ShouldBe("data-protection-key");
        keyId.Resource.ShouldBeOfType<AzureBicepResource>();
        var vaultName = keyId.Resource.Parameters["keyVaultName"].ShouldBeOfType<BicepOutputReference>();
        vaultName.Name.ShouldBe("name");
        vaultName.Resource.ShouldBeSameAs(vault);
        environments.Where(app => app.Value.ContainsKey("DataProtection__KeyVaultKeyId")).Select(app => app.Key).ShouldBe(["api"]);
    }

    [Fact]
    public async Task TheApiAndMigrationsReadTheSameDemoSwitch()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        foreach (var arguments in new[] { Array.Empty<string>(), PublishArguments })
        {
            await using var builder = await DistributedApplicationTestingBuilder.CreateAsync<Projects.Attendance_AppHost>(arguments, cancellationToken);
            var environments = await EnvironmentsAsync(builder, cancellationToken);

            var demo = environments["migrations"]["Demo__Enabled"].ShouldBeOfType<ParameterResource>();
            demo.Name.ShouldBe("demo-accounts");
            environments["api"]["Demo__Enabled"].ShouldBeSameAs(demo);
            environments.Where(app => app.Value.ContainsKey("Demo__Enabled")).Select(app => app.Key).ShouldBe(["migrations", "api"], ignoreOrder: true);
        }
    }

    private static async Task<Dictionary<string, Dictionary<string, object>>> EnvironmentsAsync(IDistributedApplicationTestingBuilder builder, CancellationToken cancellationToken)
    {
        var environments = new Dictionary<string, Dictionary<string, object>>(StringComparer.Ordinal);
        foreach (var name in Apps)
        {
            var app = builder.Resources.Single(resource => string.Equals(resource.Name, name, StringComparison.Ordinal));
            var environment = new Dictionary<string, object>(StringComparer.Ordinal);
            var context = new EnvironmentCallbackContext(builder.ExecutionContext, app, environment, cancellationToken);
            foreach (var callback in app.Annotations.OfType<EnvironmentCallbackAnnotation>())
            {
                await callback.Callback(context);
            }

            environments[name] = environment;
        }

        return environments;
    }

    private static string VaultSecretName(Dictionary<string, object> environment, string variable, AzureKeyVaultResource vault)
    {
        var secret = environment[variable].ShouldBeAssignableTo<IAzureKeyVaultSecretReference>().ShouldNotBeNull();
        secret.Resource.ShouldBeSameAs(vault);
        return secret.SecretName;
    }

    private static string[] RolesOn(IDistributedApplicationTestingBuilder builder, string name, AzureKeyVaultResource vault) =>
        [.. builder.Resources.Single(resource => string.Equals(resource.Name, name, StringComparison.Ordinal)).Annotations
            .OfType<RoleAssignmentAnnotation>()
            .Where(roles => roles.Target == vault)
            .SelectMany(roles => roles.Roles)
            .Select(role => role.Id)];

    private static IEnumerable<ParameterResource> SecretParametersIn(object value) =>
        ValuesIn(value).OfType<ParameterResource>().Where(parameter => parameter.Secret);

    private static IEnumerable<object> ValuesIn(object value)
    {
        var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
        var pending = new Stack<object>([value]);
        while (pending.TryPop(out var current))
        {
            if (!seen.Add(current))
            {
                continue;
            }

            yield return current;
            if (current is IValueWithReferences withReferences and not IAzureKeyVaultSecretReference)
            {
                foreach (var reference in withReferences.References)
                {
                    pending.Push(reference);
                }
            }
        }
    }

    private static bool ReferencesVault(object value, AzureKeyVaultResource vault) =>
        value switch
        {
            IAzureKeyVaultSecretReference secret => secret.Resource == vault,
            BicepOutputReference output => output.Resource == vault,
            _ => value == vault,
        };
}
