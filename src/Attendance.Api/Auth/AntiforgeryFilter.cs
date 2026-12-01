using Microsoft.AspNetCore.Antiforgery;

namespace Attendance.Api.Auth;

public sealed class AntiforgeryFilter(IAntiforgery antiforgery) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);

        var method = context.HttpContext.Request.Method;
        var changesState = HttpMethods.IsPost(method) || HttpMethods.IsPut(method) || HttpMethods.IsPatch(method) || HttpMethods.IsDelete(method);
        if (changesState && !await antiforgery.IsRequestValidAsync(context.HttpContext))
        {
            return Problems.AntiforgeryInvalid();
        }

        return await next(context);
    }
}
