using Attendance.Api.Clocking;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;

namespace Attendance.Api.Tests;

public sealed class IdempotencyKeyHeaderTests
{
    [Fact]
    public void AUuidIsRead()
    {
        var expected = Guid.NewGuid();

        IdempotencyKeyHeader.TryRead(Request(expected.ToString()), out var key).ShouldBeTrue();

        key.ShouldBe(expected);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-a-uuid")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    public void AnythingElseIsRefused(string value) =>
        IdempotencyKeyHeader.TryRead(Request(value), out _).ShouldBeFalse();

    [Fact]
    public void AMissingOrRepeatedHeaderIsRefused()
    {
        IdempotencyKeyHeader.TryRead(new DefaultHttpContext().Request, out _).ShouldBeFalse();
        var repeated = new DefaultHttpContext().Request;
        repeated.Headers[IdempotencyKeyHeader.Name] = new StringValues([Guid.NewGuid().ToString(), Guid.NewGuid().ToString()]);

        IdempotencyKeyHeader.TryRead(repeated, out _).ShouldBeFalse();
    }

    private static HttpRequest Request(string value)
    {
        var request = new DefaultHttpContext().Request;
        request.Headers[IdempotencyKeyHeader.Name] = value;
        return request;
    }
}
