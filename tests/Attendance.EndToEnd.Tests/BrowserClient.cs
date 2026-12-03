using System.Net;
using System.Text.Json;
using Attendance.Infrastructure.Accounts;

namespace Attendance.EndToEnd.Tests;

public sealed class BrowserClient : IDisposable
{
    public const string SignedIn = "signed-in";
    public const string EnrolMfa = "enrol-mfa";
    public const string Authenticator = "authenticator";
    public const string Passkey = "passkey";
    private const string AntiforgeryHeader = "X-XSRF-TOKEN";
    private readonly HttpClient _client;
    private readonly Lock _codeGate = new();
    private long _lastCodeStep = long.MinValue;

    public BrowserClient(Uri address)
    {
        ArgumentNullException.ThrowIfNull(address);

        Cookies = new CookieContainer();
        _client = new HttpClient(new SocketsHttpHandler { CookieContainer = Cookies, UseCookies = true, AllowAutoRedirect = false })
        {
            BaseAddress = address,
        };
        _client.DefaultRequestHeaders.Add("Origin", address.GetLeftPart(UriPartial.Authority));
    }

    public CookieContainer Cookies { get; }

    public Uri Address => _client.BaseAddress!;

    public string? AuthenticatorKey { get; private set; }

    public IReadOnlyList<string> RecoveryCodes { get; private set; } = [];

    public Task<HttpResponseMessage> GetAsync(string path, CancellationToken cancellationToken) =>
        _client.GetAsync(new Uri(path, UriKind.Relative), cancellationToken);

    public async Task<HttpResponseMessage> SendAsync(
        HttpMethod method,
        string path,
        object? body,
        CancellationToken cancellationToken,
        bool withAntiforgery = true,
        string? ifMatch = null,
        Guid? idempotencyKey = null)
    {
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative));
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        if (withAntiforgery)
        {
            request.Headers.Add(AntiforgeryHeader, await AntiforgeryTokenAsync(cancellationToken));
        }

        if (ifMatch is not null)
        {
            request.Headers.TryAddWithoutValidation("If-Match", ifMatch);
        }

        if (idempotencyKey is { } key)
        {
            request.Headers.Add("Idempotency-Key", key.ToString());
        }

        return await _client.SendAsync(request, cancellationToken);
    }

    public async Task<HttpResponseMessage> ClockAsync(string action, Guid? idempotencyKey, CancellationToken cancellationToken, object? body = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri($"/api/v1/me/{action}", UriKind.Relative));
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        request.Headers.Add(AntiforgeryHeader, await AntiforgeryTokenAsync(cancellationToken));
        if (idempotencyKey is { } key)
        {
            request.Headers.Add("Idempotency-Key", key.ToString());
        }

        return await _client.SendAsync(request, cancellationToken);
    }

    public Task<HttpResponseMessage> PostRawJsonAsync(string path, string json, CancellationToken cancellationToken) =>
        PostTextAsync(path, json, "application/json", cancellationToken);

    public Task<HttpResponseMessage> PostTextAsync(string path, string text, string mediaType, CancellationToken cancellationToken) =>
        PostContentAsync(path, new StringContent(text, System.Text.Encoding.UTF8, mediaType), cancellationToken);

    public async Task<HttpResponseMessage> PostContentAsync(string path, HttpContent content, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(path, UriKind.Relative));
        request.Content = content;
        request.Headers.Add(AntiforgeryHeader, await AntiforgeryTokenAsync(cancellationToken));
        return await _client.SendAsync(request, cancellationToken);
    }

    public Task<HttpResponseMessage> PostAsync(string path, object? body, CancellationToken cancellationToken) =>
        SendAsync(HttpMethod.Post, path, body, cancellationToken);

    public async Task ActivateAsync(string signInName, string code, string password, CancellationToken cancellationToken)
    {
        using var response = await PostAsync("/auth/activate", new { signInName, code, password }, cancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent, await response.Content.ReadAsStringAsync(cancellationToken));
    }

    public async Task<string> SignInAsync(string signInName, string password, CancellationToken cancellationToken)
    {
        using var response = await PostAsync("/auth/sign-in", new { signInName, password }, cancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(cancellationToken));
        return (await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken)).GetProperty("next").GetString()!;
    }

    public async Task EnrolAuthenticatorAsync(CancellationToken cancellationToken)
    {
        using var setup = await PostAsync("/auth/mfa/authenticator", null, cancellationToken);
        setup.StatusCode.ShouldBe(HttpStatusCode.OK, await setup.Content.ReadAsStringAsync(cancellationToken));
        var key = (await setup.Content.ReadFromJsonAsync<JsonElement>(cancellationToken)).GetProperty("sharedKey").GetString()!;
        AuthenticatorKey = key.Replace(" ", string.Empty, StringComparison.Ordinal).ToUpperInvariant();

        using var enable = await PostAsync("/auth/mfa/authenticator/enable", new { code = await UnusedCodeAsync(cancellationToken) }, cancellationToken);
        enable.StatusCode.ShouldBe(HttpStatusCode.OK, await enable.Content.ReadAsStringAsync(cancellationToken));
        RecoveryCodes = [.. (await enable.Content.ReadFromJsonAsync<JsonElement>(cancellationToken)).GetProperty("recoveryCodes").EnumerateArray().Select(code => code.GetString()!)];
    }

    public async Task AddPasskeyAsync(SoftwarePasskey passkey, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(passkey);

        using var options = await PostAsync("/auth/passkeys/creation-options", null, cancellationToken);
        options.StatusCode.ShouldBe(HttpStatusCode.OK, await options.Content.ReadAsStringAsync(cancellationToken));
        var credential = JsonElement.Parse(passkey.Create(await options.Content.ReadFromJsonAsync<JsonElement>(cancellationToken), Address));
        using var added = await PostAsync("/auth/passkeys", new { credential, name = "Test passkey" }, cancellationToken);
        added.StatusCode.ShouldBe(HttpStatusCode.NoContent, await added.Content.ReadAsStringAsync(cancellationToken));
    }

    public async Task<HttpResponseMessage> PasskeySignInResponseAsync(SoftwarePasskey passkey, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(passkey);

        using var options = await PostAsync("/auth/passkey/request-options", null, cancellationToken);
        options.StatusCode.ShouldBe(HttpStatusCode.OK, await options.Content.ReadAsStringAsync(cancellationToken));
        var credential = JsonElement.Parse(passkey.Get(await options.Content.ReadFromJsonAsync<JsonElement>(cancellationToken), Address));
        return await PostAsync("/auth/sign-in/passkey", new { credential }, cancellationToken);
    }

    public async Task<string> PasskeySignInAsync(SoftwarePasskey passkey, CancellationToken cancellationToken)
    {
        using var response = await PasskeySignInResponseAsync(passkey, cancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(cancellationToken));
        return (await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken)).GetProperty("next").GetString()!;
    }

    public string CurrentCode(int stepsAhead) =>
        Totp.Code(AuthenticatorKey ?? throw new InvalidOperationException("No authenticator is enrolled."), Totp.StepAt(DateTimeOffset.UtcNow) + stepsAhead);

    public async Task<string> UnusedCodeAsync(CancellationToken cancellationToken)
    {
        var key = AuthenticatorKey ?? throw new InvalidOperationException("No authenticator is enrolled.");
        while (true)
        {
            lock (_codeGate)
            {
                var current = Totp.StepAt(DateTimeOffset.UtcNow);
                var step = Math.Max(current, _lastCodeStep + 1);
                if (step <= current + 1)
                {
                    _lastCodeStep = step;
                    return Totp.Code(key, step);
                }
            }

            await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken);
        }
    }

    public async Task<JsonElement> SessionAsync(CancellationToken cancellationToken)
    {
        using var response = await GetAsync("/auth/session", cancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
    }

    public string SessionCookie() =>
        Cookies.GetAllCookies().Single(cookie => string.Equals(cookie.Name, "attendance", StringComparison.Ordinal)).Value;

    public void UseSessionCookie(string value) =>
        Cookies.Add(_client.BaseAddress!, new Cookie("attendance", value, "/"));

    public static async Task<string?> ProblemCodeAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(response);

        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        return body.Length > 0 && JsonElement.Parse(body).TryGetProperty("code", out var code) ? code.GetString() : null;
    }

    public static async Task ShouldRefuseAStaleSessionAsync(HttpResponseMessage response, DateTimeOffset sessionIssuedAt, string what, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(response);

        var answeredWithinTheStampInterval = DateTimeOffset.UtcNow - sessionIssuedAt < AppHostFixture.SecurityStampInterval;
        if (response.StatusCode == HttpStatusCode.Unauthorized && !answeredWithinTheStampInterval)
        {
            return;
        }

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden, what);
        (await ProblemCodeAsync(response, cancellationToken)).ShouldBe("reauthentication-required", what);
    }

    public void Dispose() => _client.Dispose();

    private async Task<string> AntiforgeryTokenAsync(CancellationToken cancellationToken)
    {
        var token = await _client.GetFromJsonAsync<JsonElement>(new Uri("/auth/antiforgery", UriKind.Relative), cancellationToken);
        return token.GetProperty("token").GetString() ?? string.Empty;
    }
}
