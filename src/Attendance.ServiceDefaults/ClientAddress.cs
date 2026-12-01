using System.Net;
using System.Net.Sockets;

namespace Attendance.ServiceDefaults;

public static class ClientAddress
{
    public const string Unknown = "unknown";
    private const int IPv6NetworkBytes = 8;

    public static string PartitionKey(IPAddress? address)
    {
        if (address is null)
        {
            return Unknown;
        }

        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (address.AddressFamily != AddressFamily.InterNetworkV6)
        {
            return address.ToString();
        }

        var bytes = address.GetAddressBytes();
        Array.Clear(bytes, IPv6NetworkBytes, bytes.Length - IPv6NetworkBytes);
        return new IPAddress(bytes) + "/64";
    }
}
