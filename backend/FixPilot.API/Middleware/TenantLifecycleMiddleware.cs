using FixPilot.Domain;
using FixPilot.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace FixPilot.API.Middleware;

public sealed class TenantLifecycleMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, FixPilotDbContext db)
    {
        var path = context.Request.Path;
        var isLifecycleAction = HttpMethods.IsPut(context.Request.Method) &&
            path.Equals("/api/organization/lifecycle", StringComparison.OrdinalIgnoreCase);
        var isProfileRead = HttpMethods.IsGet(context.Request.Method) &&
            path.Equals("/api/organization/profile", StringComparison.OrdinalIgnoreCase);
        var isWorkspaceSwitch = HttpMethods.IsPost(context.Request.Method) &&
            path.Equals("/api/auth/switch-workspace", StringComparison.OrdinalIgnoreCase);
        if (context.User.Identity?.IsAuthenticated != true)
        {
            await next(context);
            return;
        }

        var sessionIdValue = context.User.FindFirst("sid")?.Value;
        if (!Guid.TryParse(sessionIdValue, out var sessionId) ||
            !await db.AuthSessions.AsNoTracking().AnyAsync(item =>
                item.Id == sessionId &&
                item.RevokedAt == null &&
                item.ExpiresAt > DateTimeOffset.UtcNow &&
                db.Users.Any(user => user.Id == item.UserId &&
                    user.IsActive && user.EmailVerifiedAt != null)))
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            await context.Response.WriteAsJsonAsync(new { message = "This session is no longer active. Sign in again." });
            return;
        }

        if (isWorkspaceSwitch)
        {
            await next(context);
            return;
        }

        var organizationIdValue = context.User.FindFirst("organization_id")?.Value;
        var membershipIdValue = context.User.FindFirst("membership_id")?.Value;
        if (!Guid.TryParse(organizationIdValue, out var organizationId) ||
            !Guid.TryParse(membershipIdValue, out var membershipId))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await context.Response.WriteAsJsonAsync(new { message = "A valid workspace membership is required." });
            return;
        }

        var membership = await db.OrganizationMemberships.AsNoTracking()
            .Where(item =>
                item.Id == membershipId &&
                item.OrganizationId == organizationId)
            .Select(item => new
            {
                item.Status,
                item.Role,
                OrganizationStatus = item.Organization!.Status
            })
            .SingleOrDefaultAsync();
        if (membership?.Status != MembershipStatus.Active)
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await context.Response.WriteAsJsonAsync(new { message = "This workspace membership is not active." });
            return;
        }

        if (!context.User.IsInRole(membership.Role.ToString()))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await context.Response.WriteAsJsonAsync(new { message = "Workspace permissions changed. Switch workspaces to refresh access." });
            return;
        }

        if (membership.OrganizationStatus != OrganizationStatus.Active &&
            !((isLifecycleAction || isProfileRead) &&
                (context.User.IsInRole("Admin") || context.User.IsInRole("Owner"))))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await context.Response.WriteAsJsonAsync(new { message = "This organization is not active." });
            return;
        }

        await next(context);
    }
}
