using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Azure;
using Aspire.Hosting.JavaScript;
using Aspire.Hosting.Testing;
using Azure.Provisioning.KeyVault;

namespace Attendance.EndToEnd.Tests;

public sealed class AppHostModelTests
{
    private static readonly string[] PublishArguments = ["--operation", "publish", "Pipeline:ClearCache=true"];
    private static readonly string[] Apps = ["migrations", "api", "gateway", "worker"];
    private static readonly string SecretsUser = KeyVaultBuiltInRole.KeyVaultSecretsUser.ToString();
    private static readonly string CryptoServiceEncryptionUser = KeyVaultBuiltInRole.KeyVaultCryptoServiceEncryptionUser.ToString();
    private static readonly string[] PrivateNetworks = ["10.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16", "100.64.0.0/10"];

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
        VaultSecretName(environments["worker"], "ConnectionStrings__redis", vault).ShouldBe("redis");
        builder.Resources.OfType<AzureKeyVaultSecretResource>().Select(secret => secret.SecretName)
            .ShouldBe(["operator-activation-code", "redis"], ignoreOrder: true);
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
        RolesOn(builder, "api", vault).ShouldBe([CryptoServiceEncryptionUser]);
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
    public async Task PublishedDatabaseUsersBelongToTheAppsOwnIdentitiesWithNoPassword()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var builder = await DistributedApplicationTestingBuilder.CreateAsync<Projects.Attendance_AppHost>(PublishArguments, cancellationToken);
        var environments = await EnvironmentsAsync(builder, cancellationToken);
        var migrations = environments["migrations"];

        foreach (var (app, login, user) in new[] { ("api", "ApiLogin", "attendance_api"), ("worker", "WorkerLogin", "attendance_worker") })
        {
            var identity = builder.Resources.Single(resource => string.Equals(resource.Name, app, StringComparison.Ordinal))
                .Annotations.OfType<AppIdentityAnnotation>().ShouldHaveSingleItem().IdentityResource
                .ShouldBeOfType<AzureUserAssignedIdentityResource>();
            identity.Name.ShouldBe($"{app}-identity");
            migrations[$"Database__{login}__Name"].ShouldBe(user);
            var clientId = migrations[$"Database__{login}__ClientId"].ShouldBeOfType<BicepOutputReference>();
            clientId.Name.ShouldBe("clientId");
            clientId.Resource.ShouldBeSameAs(identity);
        }

        migrations.Keys.ShouldNotContain(key => key.EndsWith("__Password", StringComparison.Ordinal));
        builder.Resources.OfType<ParameterResource>().Select(parameter => parameter.Name)
            .ShouldNotContain(name => name.StartsWith("sql-", StringComparison.Ordinal) || name.StartsWith("attendance-", StringComparison.Ordinal));
    }

    [Fact]
    public async Task PublishedAppsTrustOnlyContainerAppsPrivateHopsAndTheApiKnowsTheGatewayHost()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var builder = await DistributedApplicationTestingBuilder.CreateAsync<Projects.Attendance_AppHost>(PublishArguments, cancellationToken);
        var environments = await EnvironmentsAsync(builder, cancellationToken);

        TrustedNetworks(environments["gateway"], "Ingress").ShouldBe(PrivateNetworks);
        environments["gateway"]["Ingress__ForwardLimit"].ShouldBe("1");
        TrustedNetworks(environments["api"], "Gateway").ShouldBe(PrivateNetworks);
        environments["api"]["Gateway__ForwardLimit"].ShouldBe("2");
        var domain = environments["api"]["Auth__PasskeyServerDomain"].ShouldBeOfType<ReferenceExpression>();
        domain.Format.ShouldBe("gateway.{0}");
        var defaultDomain = domain.ValueProviders.ShouldHaveSingleItem().ShouldBeOfType<BicepOutputReference>();
        defaultDomain.Name.ShouldBe("AZURE_CONTAINER_APPS_ENVIRONMENT_DEFAULT_DOMAIN");
        defaultDomain.Resource.Name.ShouldBe("aca");
        builder.Resources.OfType<ParameterResource>().ShouldNotContain(parameter => parameter.Name == "passkey-server-domain");
    }

    [Fact]
    public async Task LocalRunsTakeThePasskeyDomainFromItsParameter()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var builder = await DistributedApplicationTestingBuilder.CreateAsync<Projects.Attendance_AppHost>([], cancellationToken);
        var environments = await EnvironmentsAsync(builder, cancellationToken);

        environments["api"]["Auth__PasskeyServerDomain"].ShouldBeOfType<ParameterResource>().Name.ShouldBe("passkey-server-domain");
        environments["api"].Keys.ShouldNotContain(key => key.StartsWith("Gateway__", StringComparison.Ordinal));
        environments["gateway"].Keys.ShouldNotContain(key => key.StartsWith("Ingress__", StringComparison.Ordinal));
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

    [Fact]
    public async Task ParametersWithADefaultTakeTheirConfiguredValue()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        string[] configured = ["Parameters:operator-sign-in-name=ops-configured@platform", "Parameters:demo-accounts=false"];

        await using (var unset = await DistributedApplicationTestingBuilder.CreateAsync<Projects.Attendance_AppHost>([], cancellationToken))
        {
            var environments = await EnvironmentsAsync(unset, cancellationToken);
            (await ValueOfAsync(environments["migrations"]["Platform__Operator__SignInName"], cancellationToken)).ShouldBe("operator@platform");
            (await ValueOfAsync(environments["migrations"]["Demo__Enabled"], cancellationToken)).ShouldBe("true");
            (await ValueOfAsync(environments["api"]["Auth__PasskeyServerDomain"], cancellationToken)).ShouldBe("localhost");
        }

        foreach (var arguments in new[] { configured, [.. PublishArguments, .. configured] })
        {
            await using var builder = await DistributedApplicationTestingBuilder.CreateAsync<Projects.Attendance_AppHost>(arguments, cancellationToken);
            var environments = await EnvironmentsAsync(builder, cancellationToken);
            (await ValueOfAsync(environments["migrations"]["Platform__Operator__SignInName"], cancellationToken)).ShouldBe("ops-configured@platform", string.Join(' ', arguments));
            (await ValueOfAsync(environments["migrations"]["Demo__Enabled"], cancellationToken)).ShouldBe("false");
            (await ValueOfAsync(environments["api"]["Demo__Enabled"], cancellationToken)).ShouldBe("false");
        }
    }

    private static async Task<string?> ValueOfAsync(object value, CancellationToken cancellationToken) =>
        await value.ShouldBeOfType<ParameterResource>().GetValueAsync(cancellationToken);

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

    private static string[] TrustedNetworks(Dictionary<string, object> environment, string section) =>
        [.. environment.Where(variable => variable.Key.StartsWith($"{section}__TrustedNetworks__", StringComparison.Ordinal))
            .OrderBy(variable => variable.Key, StringComparer.Ordinal)
            .Select(variable => variable.Value.ShouldBeOfType<string>())];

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
