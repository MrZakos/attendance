using Attendance.Api.Auth;
using Azure.Identity;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Attendance.Api.Tests;

public sealed class KeyRingProtectionTests
{
    private const string KeyId = "https://attendance.vault.azure.net/keys/data-protection";

    [Theory]
    [InlineData(KeyId, true)]
    [InlineData("https://attendance.vault.azure.net/keys/Data-Protection-2", true)]
    [InlineData("https://attendance.vault.azure.net/keys/data-protection/0123456789abcdef0123456789abcdef", false)]
    [InlineData("https://attendance.vault.azure.net/keys/data-protection/", false)]
    [InlineData("https://attendance.vault.azure.net/keys/data_protection", false)]
    [InlineData("https://attendance.vault.azure.net/secrets/data-protection", false)]
    [InlineData("https://attendance.vault.azure.net/keys/data-protection?api-version=7.5", false)]
    [InlineData("https://attendance.vault.azure.net:8443/keys/data-protection", false)]
    [InlineData("https://reader@attendance.vault.azure.net/keys/data-protection", false)]
    [InlineData("http://attendance.vault.azure.net/keys/data-protection", false)]
    [InlineData("data-protection", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void OnlyTheVersionlessAddressOfAKeyVaultKeyIsAccepted(string? keyId, bool accepted) =>
        KeyRingProtection.IsVersionlessKeyId(keyId).ShouldBe(accepted);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void OutsideDevelopmentTheKeyIsRequired(string? keyId) =>
        Should.Throw<InvalidOperationException>(() => KeyManagement(keyId, development: false))
            .Message.ShouldContain(KeyRingProtection.KeyIdSetting);

    [Fact]
    public void AnInvalidKeyIsRefusedInDevelopmentToo() =>
        Should.Throw<InvalidOperationException>(() => KeyManagement($"{KeyId}/0123456789abcdef0123456789abcdef", development: true));

    [Fact]
    public void DevelopmentWithoutAKeyLeavesTheKeyRingUnwrapped() =>
        KeyManagement(keyId: null, development: true).XmlEncryptor.ShouldBeNull();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AConfiguredKeyWrapsTheKeyRingWithKeyVault(bool development) =>
        KeyManagement(KeyId, development).XmlEncryptor.ShouldNotBeNull().GetType().Assembly
            .ShouldBe(typeof(AzureDataProtectionKeyVaultKeyBuilderExtensions).Assembly);

    [Fact]
    public void TheKeyIsReadWithTheUserAssignedIdentityNamedByAzureClientId()
    {
        const string clientId = "8f0b6c1e-4d2a-4f3b-9c5d-7e6a1b2c3d4e";
        var identity = KeyRingProtection.IdentityFor(clientId).ToString();

        identity.ShouldBe(ManagedIdentityId.FromUserAssignedClientId(clientId).ToString());
        identity.ShouldNotBe(ManagedIdentityId.SystemAssigned.ToString(), StringComparer.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    public void WithoutAzureClientIdTheSystemAssignedIdentityIsUsed(string? clientId) =>
        KeyRingProtection.IdentityFor(clientId).ToString().ShouldBe(ManagedIdentityId.SystemAssigned.ToString());

    private static KeyManagementOptions KeyManagement(string? keyId, bool development)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal) { [KeyRingProtection.KeyIdSetting] = keyId })
            .Build();
        var services = new ServiceCollection();
        services.AddDataProtection()
            .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(Path.GetTempPath(), "attendance-unused-key-ring")))
            .ProtectKeysWithKeyVault(configuration, development);
        using var provider = services.BuildServiceProvider();
        return provider.GetRequiredService<IOptions<KeyManagementOptions>>().Value;
    }
}
