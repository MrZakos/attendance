using System.Text.RegularExpressions;

namespace Attendance.Domain.Accounts;

public readonly partial record struct SignInName
{
    public const string PlatformCompanyCode = "platform";
    private const char Separator = '@';

    private SignInName(string localName, string companyCode)
    {
        LocalName = localName;
        CompanyCode = companyCode;
    }

    public string LocalName { get; }

    public string CompanyCode { get; }

    public static bool IsValidLocalName(string? value) => value is not null && LocalNamePattern().IsMatch(value);

    public static bool IsValidCompanyCode(string? value) => value is not null && CompanyCodePattern().IsMatch(value);

    public static bool TryCreate(string? localName, string? companyCode, out SignInName signInName)
    {
        var local = Normalize(localName);
        var company = Normalize(companyCode);
        if (!IsValidLocalName(local) || !IsValidCompanyCode(company))
        {
            signInName = default;
            return false;
        }

        signInName = new SignInName(local!, company!);
        return true;
    }

    public static bool TryParse(string? value, out SignInName signInName)
    {
        var separator = value?.LastIndexOf(Separator) ?? -1;
        if (separator <= 0)
        {
            signInName = default;
            return false;
        }

        return TryCreate(value![..separator], value[(separator + 1)..], out signInName);
    }

    public override string ToString() => $"{LocalName}{Separator}{CompanyCode}";

    private static string? Normalize(string? value) => value?.Trim().ToLowerInvariant();

    [GeneratedRegex("^[a-z0-9][a-z0-9._-]{0,63}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex LocalNamePattern();

    [GeneratedRegex("^[a-z0-9][a-z0-9-]{1,29}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex CompanyCodePattern();
}
