using System.Buffers.Binary;
using Attendance.Application.Identity;

namespace Attendance.Infrastructure.Identity;

internal sealed class SqlServerSequentialIdGenerator : IIdGenerator
{
    private const int GuidLength = 16;
    private const int MostSignificantGroupStart = 10;
    private const int SecondGroupStart = 8;
    private const int CounterBytesInMostSignificantGroup = 6;
    private long _counter = DateTime.UtcNow.Ticks;

    public Guid NewId()
    {
        Span<byte> guid = stackalloc byte[GuidLength];
        Guid.NewGuid().TryWriteBytes(guid);

        Span<byte> counter = stackalloc byte[sizeof(long)];
        BinaryPrimitives.WriteInt64BigEndian(counter, Interlocked.Increment(ref _counter));
        counter[..CounterBytesInMostSignificantGroup].CopyTo(guid[MostSignificantGroupStart..]);
        counter[CounterBytesInMostSignificantGroup..].CopyTo(guid[SecondGroupStart..MostSignificantGroupStart]);

        return new Guid(guid);
    }
}
