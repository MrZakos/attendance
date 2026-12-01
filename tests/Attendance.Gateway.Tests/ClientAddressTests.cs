using System.Net;
using Attendance.ServiceDefaults;

namespace Attendance.Gateway.Tests;

public sealed class ClientAddressTests
{
    [Theory]
    [InlineData("203.0.113.7", "203.0.113.7")]
    [InlineData("::ffff:203.0.113.7", "203.0.113.7")]
    [InlineData("2001:db8:1:2:aaaa:bbbb:cccc:dddd", "2001:db8:1:2::/64")]
    [InlineData("2001:db8:1:2::1", "2001:db8:1:2::/64")]
    public void SignInLimitIsSharedPerHostOrPerIPv6Network(string address, string partition) =>
        ClientAddress.PartitionKey(IPAddress.Parse(address)).ShouldBe(partition);

    [Fact]
    public void MissingAddressFallsIntoOneSharedPartition() =>
        ClientAddress.PartitionKey(null).ShouldBe(ClientAddress.Unknown);
}
