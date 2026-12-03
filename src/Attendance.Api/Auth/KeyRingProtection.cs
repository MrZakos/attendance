using System.Diagnostics.CodeAnalysis;
using Azure.Identity;
using Microsoft.AspNetCore.DataProtection;

namespace Attendance.Api.Auth;

public static class KeyRingProtection
{
    public const string KeyIdSetting = "DataProtection:KeyVaultKeyId";
    public const string ClientIdSetting = "AZURE_CLIENT_ID";
    private const string KeysSegment = "keys/";
    private const int LongestKeyName = 127;

    public static IDataProtectionBuilder ProtectKeysWithKeyVault(this IDataProtectionBuilder dataProtection, IConfiguration configuration, bool development)
    {
        ArgumentNullException.ThrowIfNull(dataProtection);
        ArgumentNullException.ThrowIfNull(configuration);

        var keyId = configuration[KeyIdSetting];
        if (development && string.IsNullOrEmpty(keyId))
        {
            return dataProtection;
        }

        if (!IsVersionlessKeyId(keyId))
        {
            throw new InvalidOperationException($"{KeyIdSetting} must be the versionless https address of a Key Vault key: https://<vault>/keys/<name>.");
        }

        return dataProtection.ProtectKeysWithAzureKeyVault(new Uri(keyId), Credential(configuration[ClientIdSetting]));
    }

    public static bool IsVersionlessKeyId([NotNullWhen(true)] string? keyId) =>
        Uri.TryCreate(keyId, UriKind.Absolute, out var address)
        && string.Equals(address.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal)
        && address.IsDefaultPort
        && address.UserInfo.Length == 0
        && address.Query.Length == 0
        && address.Fragment.Length == 0
        && address.Segments is ["/", KeysSegment, var name]
        && IsKeyName(name);

    private static bool IsKeyName(string name) =>
        name.Length is > 0 and <= LongestKeyName && name.All(character => char.IsAsciiLetterOrDigit(character) || character == '-');

    private static ManagedIdentityCredential Credential(string? clientId) =>
        new ManagedIdentityCredential(string.IsNullOrEmpty(clientId) ? ManagedIdentityId.SystemAssigned : ManagedIdentityId.FromUserAssignedClientId(clientId));
}
