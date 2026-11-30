using Attendance.Application.Tenancy;
using Attendance.Domain.Identity;

namespace Attendance.Application.Tests;

public sealed class TenantContextTests
{
    [Fact]
    public void RequestStartsWithoutACompany() => new TenantContext().TenantId.ShouldBeNull();

    [Fact]
    public void CompanyOfARequestCanBeSetAgainToTheSameValue()
    {
        var company = new TenantId(Guid.NewGuid());
        var context = new TenantContext();

        context.Set(company);
        context.Set(company);

        context.TenantId.ShouldBe(company);
    }

    [Fact]
    public void CompanyOfARequestCannotChange()
    {
        var context = new TenantContext();
        context.Set(new TenantId(Guid.NewGuid()));

        Should.Throw<InvalidOperationException>(() => context.Set(new TenantId(Guid.NewGuid())));
    }
}
