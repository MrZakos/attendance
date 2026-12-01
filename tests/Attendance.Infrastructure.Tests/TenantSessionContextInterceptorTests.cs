using System.Data;
using Attendance.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Attendance.Infrastructure.Tests;

public sealed class TenantSessionContextInterceptorTests
{
    private readonly InvalidOperationException _failure = new("The session value could not be set.");

    [Fact]
    public async Task AConnectionThatCouldNotTakeTheCompanyIsClosed()
    {
        await using var connection = new FailingConnection(_failure);
        await connection.OpenAsync(TestContext.Current.CancellationToken);

        var thrown = await Should.ThrowAsync<InvalidOperationException>(() =>
            new TenantSessionContextInterceptor().ConnectionOpenedAsync(connection, Opened(connection), TestContext.Current.CancellationToken));

        thrown.ShouldBeSameAs(_failure);
        connection.State.ShouldBe(ConnectionState.Closed);
    }

    [Fact]
    public void TheSynchronousPathClosesItToo()
    {
        using var connection = new FailingConnection(_failure);
        connection.Open();

        Should.Throw<InvalidOperationException>(() => new TenantSessionContextInterceptor().ConnectionOpened(connection, Opened(connection)))
            .ShouldBeSameAs(_failure);

        connection.State.ShouldBe(ConnectionState.Closed);
    }

    private static ConnectionEndEventData Opened(FailingConnection connection) =>
        new(null!, null!, connection, context: null, Guid.NewGuid(), async: true, DateTimeOffset.UtcNow, TimeSpan.Zero);
}
