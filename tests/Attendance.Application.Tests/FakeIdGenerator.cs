using Attendance.Application.Identity;

namespace Attendance.Application.Tests;

internal sealed class FakeIdGenerator : IIdGenerator
{
    public Guid NewId() => Guid.NewGuid();
}
