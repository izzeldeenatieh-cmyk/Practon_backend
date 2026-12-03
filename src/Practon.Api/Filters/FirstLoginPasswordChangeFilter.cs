using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Practon.Infrastructure.Identity;

namespace Practon.Api.Filters;

public sealed class FirstLoginPasswordChangeFilter : IAsyncActionFilter
{
    private readonly UserManager<ApplicationUser> _userManager;

    public FirstLoginPasswordChangeFilter(UserManager<ApplicationUser> userManager)
    {
        _userManager = userManager;
    }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var path = context.HttpContext.Request.Path.Value?.ToLowerInvariant() ?? string.Empty;

        if (path.StartsWith("/api/auth/login") ||
            path.StartsWith("/api/auth/me") ||
            path.StartsWith("/api/auth/change-initial-password") ||
            path.StartsWith("/api/auth/logout") ||
            path.StartsWith("/api/auth/csrf"))
        {
            await next();
            return;
        }

        if (context.HttpContext.User.Identity?.IsAuthenticated == true)
        {
            var user = await _userManager.GetUserAsync(context.HttpContext.User);
            if (user is null || !user.IsActive)
            {
                context.Result = new UnauthorizedResult();
                return;
            }

            if (user.MustChangePassword)
            {
                context.Result = new ObjectResult(new
                {
                    message = "Initial password change is required before accessing platform resources.",
                    mustChangePassword = true
                })
                {
                    StatusCode = StatusCodes.Status403Forbidden
                };
                return;
            }
        }

        await next();
    }
}