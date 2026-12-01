namespace Attendance.Api.Auth;

public static class PasskeyRules
{
    public const string Required = "required";
    public const string NoAttestation = "none";
    public const int LongestName = 100;
    public const int LongestCredentialJson = 16 * 1024;
    public const int MostPerPerson = 10;
    private const string Localhost = "localhost";

    public static bool IsAllowedOrigin(string? origin, bool crossOrigin, string? topOrigin, string? serverDomain, bool development)
    {
        if (crossOrigin
            || !string.IsNullOrEmpty(topOrigin)
            || string.IsNullOrEmpty(serverDomain)
            || !Uri.TryCreate(origin, UriKind.Absolute, out var address)
            || !string.Equals(address.GetLeftPart(UriPartial.Authority), origin, StringComparison.Ordinal)
            || !string.Equals(address.Host, serverDomain, StringComparison.Ordinal))
        {
            return false;
        }

        return (string.Equals(address.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal) && address.IsDefaultPort)
            || (development && string.Equals(address.Scheme, Uri.UriSchemeHttp, StringComparison.Ordinal) && address.IsLoopback);
    }

    public static bool IsProductionDomain(string? domain) =>
        !string.IsNullOrEmpty(domain)
        && !string.Equals(domain, Localhost, StringComparison.Ordinal)
        && string.Equals(domain, domain.ToLowerInvariant(), StringComparison.Ordinal)
        && domain.Contains('.', StringComparison.Ordinal)
        && Uri.CheckHostName(domain) == UriHostNameType.Dns;
}
