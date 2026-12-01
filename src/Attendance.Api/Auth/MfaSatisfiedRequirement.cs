using Microsoft.AspNetCore.Authorization;

namespace Attendance.Api.Auth;

public sealed class MfaSatisfiedRequirement : AuthorizationHandler<MfaSatisfiedRequirement>, IAuthorizationRequirement
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, MfaSatisfiedRequirement requirement)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (SessionFacts.MfaSatisfied(context.User))
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}
