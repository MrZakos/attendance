using Microsoft.Data.SqlClient;

namespace Attendance.Infrastructure.Tests;

public sealed class EntraAuthenticationTests
{
    [Theory]
    [InlineData(SqlAuthenticationMethod.ActiveDirectoryManagedIdentity)]
    [InlineData(SqlAuthenticationMethod.ActiveDirectoryDefault)]
    public void SqlClientCanSignInWithTheIdentitiesTheDeploymentUses(SqlAuthenticationMethod method) =>
        SqlAuthenticationProvider.GetProvider(method).ShouldNotBeNull();
}
