using Attendance.Application.Tenancy;
using Attendance.Domain.Identity;

namespace Attendance.Api.Auth;

public sealed class CompanySessionMiddleware(RequestDelegate next)
{
    public Task InvokeAsync(HttpContext context, TenantContext companies)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(companies);

        if (SessionFacts.Company(context.User) is { } company)
        {
            companies.Set(new TenantId(company));
        }

        return next(context);
    }
}
