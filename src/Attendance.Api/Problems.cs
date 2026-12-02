namespace Attendance.Api;

public static class Problems
{
    public const string CodeExtension = "code";

    public static IResult Of(int status, string code, string title) =>
        TypedResults.Problem(statusCode: status, title: title, extensions: new Dictionary<string, object?>(StringComparer.Ordinal) { [CodeExtension] = code });

    public static IResult InvalidField(string field, string message) =>
        TypedResults.ValidationProblem(
            new Dictionary<string, string[]>(StringComparer.Ordinal) { [field] = [message] },
            extensions: new Dictionary<string, object?>(StringComparer.Ordinal) { [CodeExtension] = "invalid-request" });

    public static IResult InvalidValue(string field, string code, string message, IReadOnlyList<string> offsets)
    {
        ArgumentNullException.ThrowIfNull(offsets);

        var extensions = new Dictionary<string, object?>(StringComparer.Ordinal) { [CodeExtension] = code };
        if (offsets.Count > 0)
        {
            extensions["offsets"] = offsets.ToArray();
        }

        return TypedResults.ValidationProblem(new Dictionary<string, string[]>(StringComparer.Ordinal) { [field] = [message] }, extensions: extensions);
    }

    public static IResult InvalidCredentials() =>
        Of(StatusCodes.Status401Unauthorized, "invalid-credentials", "The sign-in name, password or code is not correct.");

    public static IResult AccountInactive() => Of(StatusCodes.Status403Forbidden, "account-inactive", "This account is deactivated.");

    public static IResult PreconditionRequired() =>
        Of(StatusCodes.Status428PreconditionRequired, "precondition-required", "Send the ETag you read in If-Match.");

    public static IResult StaleVersion() =>
        Of(StatusCodes.Status412PreconditionFailed, "stale-version", "It changed since you read it; read it again.");

    public static IResult NotFound(string title) => Of(StatusCodes.Status404NotFound, "not-found", title);

    public static IResult CompanySuspended() => Of(StatusCodes.Status403Forbidden, "company-suspended", "This company is suspended.");

    public static IResult MfaRequired() => Of(StatusCodes.Status403Forbidden, "mfa-required", "Two-step sign-in is needed first.");

    public static IResult ReauthenticationRequired() =>
        Of(StatusCodes.Status403Forbidden, "reauthentication-required", "Sign in again with two-step sign-in to do this.");

    public static IResult ActivationCodeInvalid() =>
        Of(StatusCodes.Status400BadRequest, "activation-code-invalid", "The sign-in name or activation code is not valid.");

    public static IResult PasskeyLimit() =>
        Of(StatusCodes.Status409Conflict, "passkey-limit", $"A person can keep at most {Auth.PasskeyRules.MostPerPerson} passkeys.");

    public static IResult PasskeyInvalid() => Of(StatusCodes.Status400BadRequest, "passkey-invalid", "The passkey could not be verified.");

    public static IResult SecondFactorInvalid() => Of(StatusCodes.Status400BadRequest, "second-factor-invalid", "The code is not valid.");

    public static IResult AntiforgeryInvalid() =>
        Of(StatusCodes.Status400BadRequest, "antiforgery-invalid", "The request is missing a valid antiforgery token.");
}
