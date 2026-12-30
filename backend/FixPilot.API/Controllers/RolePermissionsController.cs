using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using FixPilot.API.Services;
using FixPilot.Domain;
using FixPilot.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FixPilot.API.Controllers;

[ApiController]
[Authorize(Policy = "permission:security.manage")]
[Route("api/permissions")]
public sealed class RolePermissionsController(FixPilotDbContext db) : ControllerBase
{
    [HttpGet("catalog")]
    public ActionResult<IReadOnlyList<string>> GetCatalog() => Ok(PermissionCatalog.All);

    [HttpGet("{role}")]
    public async Task<ActionResult<RolePermissionsDto>> Get(string role)
    {
        if (!TryParseRole(role, out var parsedRole))
            return BadRequest(new { message = "Select a supported organization role." });
        var organizationId = GetOrganizationId();
        var defaults = PermissionCatalog.Defaults[parsedRole];
        var overrides = await db.OrganizationRolePermissions.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId &&
                item.Role == parsedRole.ToString())
            .ToDictionaryAsync(item => item.Permission, item => item.IsGranted);
        return Ok(new RolePermissionsDto(
            parsedRole.ToString(),
            PermissionCatalog.All.Select(permission => new PermissionGrantDto(
                permission,
                overrides.TryGetValue(permission, out var granted)
                    ? granted
                    : defaults.Contains(permission))).ToArray()));
    }

    [HttpPut("{role}")]
    public async Task<ActionResult<RolePermissionsDto>> Update(
        string role,
        UpdateRolePermissionsRequest input)
    {
        if (!TryParseRole(role, out var parsedRole) || parsedRole == UserRole.Owner)
            return BadRequest(new { message = "Select a configurable organization role." });
        if (parsedRole == UserRole.Admin && !User.IsInRole("Owner"))
            return Forbid();
        if (!User.IsInRole("Owner") && !User.IsInRole("Admin"))
            return Forbid();

        if (input.Permissions.Any(string.IsNullOrWhiteSpace))
            return BadRequest(new { message = "The permission list contains an empty value." });
        var submitted = input.Permissions
            .Select(permission => permission.Trim())
            .ToHashSet(StringComparer.Ordinal);
        if (submitted.Count != input.Permissions.Count ||
            submitted.Any(permission => !PermissionCatalog.All.Contains(
                permission, StringComparer.Ordinal)))
            return BadRequest(new { message = "The permission list contains duplicates or unsupported values." });

        var organizationId = GetOrganizationId();
        var defaults = PermissionCatalog.Defaults[parsedRole];
        var current = await db.OrganizationRolePermissions
            .Where(item => item.OrganizationId == organizationId &&
                item.Role == parsedRole.ToString())
            .ToListAsync();
        var currentByPermission = current.ToDictionary(item => item.Permission);
        foreach (var permission in PermissionCatalog.All)
        {
            var granted = submitted.Contains(permission);
            if (currentByPermission.TryGetValue(permission, out var existing))
            {
                if (granted == defaults.Contains(permission))
                    db.OrganizationRolePermissions.Remove(existing);
                else
                    existing.IsGranted = granted;
            }
            else if (granted != defaults.Contains(permission))
                db.OrganizationRolePermissions.Add(new OrganizationRolePermission
                {
                    OrganizationId = organizationId,
                    Role = parsedRole.ToString(),
                    Permission = permission,
                    IsGranted = granted
                });
        }

        var now = DateTimeOffset.UtcNow;
        await db.AuthSessions
            .Where(item => item.OrganizationId == organizationId &&
                item.RevokedAt == null && item.ExpiresAt > now)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(item => item.RevokedAt, now)
                .SetProperty(item => item.RevokeReason, "permissions-changed"));
        if (Guid.TryParse(User.FindFirstValue("sub") ??
                User.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId))
            db.LoginSecurityEvents.Add(AuthSessionService.CreateEvent(
                actorId, organizationId, User.FindFirstValue("email") ?? "",
                HttpContext, LoginSecurityEventType.PermissionChanged,
                $"Permissions changed for the {parsedRole} role."));
        await db.SaveChangesAsync();

        return await Get(parsedRole.ToString());
    }

    private Guid GetOrganizationId() =>
        Guid.TryParse(User.FindFirstValue("organization_id"), out var organizationId)
            ? organizationId
            : throw new InvalidOperationException("Organization claim is missing.");

    private static bool TryParseRole(string value, out UserRole role) =>
        Enum.TryParse(value, true, out role) && Enum.IsDefined(role);
}

public sealed record UpdateRolePermissionsRequest(
    [param: Required, MinLength(1)] IReadOnlyList<string> Permissions);

public sealed record RolePermissionsDto(
    string Role, IReadOnlyList<PermissionGrantDto> Permissions);

public sealed record PermissionGrantDto(string Name, bool Granted);
