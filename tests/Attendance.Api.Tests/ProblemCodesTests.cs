using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Attendance.Api.Tests;

public sealed class ProblemCodesTests
{
    [Theory]
    [InlineData(400, "invalid-request")]
    [InlineData(401, "authentication-required")]
    [InlineData(403, "forbidden")]
    [InlineData(404, "not-found")]
    [InlineData(413, "request-too-large")]
    [InlineData(429, "rate-limited")]
    [InlineData(500, "server-error")]
    [InlineData(502, "server-error")]
    public void FrameworkProblemsGetAStableCode(int status, string code) => ProblemCodes.For(status).ShouldBe(code);

    [Fact]
    public void AnExistingCodeIsKept()
    {
        var problem = new ProblemDetails { Status = 409 };
        problem.Extensions[Problems.CodeExtension] = "already-clocked-in";

        ProblemCodes.AddDefault(new ProblemDetailsContext { HttpContext = new DefaultHttpContext(), ProblemDetails = problem });

        problem.Extensions[Problems.CodeExtension].ShouldBe("already-clocked-in");
    }

    [Fact]
    public void AProblemWithoutAStatusTakesTheResponseStatus()
    {
        var problem = new ProblemDetails();
        var http = new DefaultHttpContext();
        http.Response.StatusCode = 404;

        ProblemCodes.AddDefault(new ProblemDetailsContext { HttpContext = http, ProblemDetails = problem });

        problem.Extensions[Problems.CodeExtension].ShouldBe("not-found");
    }

    [Fact]
    public void AMissingCodeFollowsTheStatus()
    {
        var problem = new ProblemDetails { Status = 404 };

        ProblemCodes.AddDefault(new ProblemDetailsContext { HttpContext = new DefaultHttpContext(), ProblemDetails = problem });

        problem.Extensions[Problems.CodeExtension].ShouldBe("not-found");
    }
}
