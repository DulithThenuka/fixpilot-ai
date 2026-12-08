using System.Security.Claims;

namespace FixPilot.API.Services;

public static class TenantClaims
{
    public static bool TryGetOrganizationId(ClaimsPrincipal principal, out Guid organizationId) =>
        Guid.TryParse(principal.FindFirst("organization_id")?.Value, out organizationId);

    public static bool TryGetMembershipId(ClaimsPrincipal principal, out Guid membershipId) =>
        Guid.TryParse(principal.FindFirst("membership_id")?.Value, out membershipId);

    public static bool TryGetUserId(ClaimsPrincipal principal, out Guid userId) =>
        Guid.TryParse(principal.FindFirst("sub")?.Value ??
            principal.FindFirst(ClaimTypes.NameIdentifier)?.Value, out userId);
}
