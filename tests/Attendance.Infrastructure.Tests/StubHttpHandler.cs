using System.Net;
using System.Text;

namespace Attendance.Infrastructure.Tests;

internal sealed class StubHttpHandler(HttpStatusCode status, string body, Action<HttpResponseMessage>? decorate = null) : HttpMessageHandler
{
    public int Calls { get; private set; }

    public Uri? LastRequestUri { get; private set; }

    public bool LastRequestAskedForNoCache { get; private set; }

    public static StubHttpHandler Json(string body) => new(HttpStatusCode.OK, body);

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Calls++;
        LastRequestUri = request.RequestUri;
        LastRequestAskedForNoCache = request.Headers.CacheControl?.NoCache ?? false;

        var response = new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        decorate?.Invoke(response);
        return Task.FromResult(response);
    }
}
