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
[Route("api/permissions/custom-roles")]
public sealed class CustomRolesController(FixPilotDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<CustomRoleDto>>> Get()
    {
        if (!TenantClaims.TryGetOrganizationId(User, out var organizationId))
            return Unauthorized();

        var roles = await db.OrganizationCustomRoles.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId)
            .OrderBy(item => item.Name)
            .ToListAsync();
        var roleKeys = roles.Select(RoleKey).ToArray();
        var grants = await db.OrganizationRolePermissions.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId &&
                roleKeys.Contains(item.Role) && item.IsGranted)
            .ToListAsync();
        var grantsByRole = grants
            .GroupBy(item => item.Role)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<string>)group
                    .Select(item => item.Permission)
                    .Order(StringComparer.Ordinal)
                    .ToArray());

        return Ok(roles.Select(role => new CustomRoleDto(
            role.Id, role.Name, role.BaseRole.ToString(), role.IsActive,
            grantsByRole.GetValueOrDefault(RoleKey(role), Array.Empty<string>()),
            role.CreatedAt, role.UpdatedAt)).ToArray());
    }

    [HttpGet("{roleId:guid}")]
    public async Task<ActionResult<CustomRoleDto>> GetById(Guid roleId)
    {
        if (!TenantClaims.TryGetOrganizationId(User, out var organizationId))
            return Unauthorized();
        var role = await db.OrganizationCustomRoles.AsNoTracking()
            .SingleOrDefaultAsync(item =>
                item.Id == roleId && item.OrganizationId == organizationId);
        if (role is null)
            return NotFound();

        var permissions = await db.OrganizationRolePermissions.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId &&
                item.Role == RoleKey(role) && item.IsGranted)
            .OrderBy(item => item.Permission)
            .Select(item => item.Permission)
            .ToArrayAsync();
        return Ok(new CustomRoleDto(
            role.Id, role.Name, role.BaseRole.ToString(), role.IsActive,
            permissions, role.CreatedAt, role.UpdatedAt));
    }

    [HttpPost]
    public async Task<ActionResult<CustomRoleDto>> Create(CreateCustomRoleRequest input)
    {
        if (!TenantClaims.TryGetOrganizationId(User, out var organizationId))
            return Unauthorized();
        if (!TryParseBaseRole(input.BaseRole, out var baseRole))
            return BadRequest(new { message = "Custom roles must be based on Manager or Technician." });
        if (string.IsNullOrWhiteSpace(input.Name))
            return BadRequest(new { message = "A custom role name is required." });
        if (!TryValidatePermissions(input.Permissions, out var permissions))
            return BadRequest(new { message = "The permission list contains duplicates or unsupported values." });

        var name = input.Name.Trim();
        if (IsReservedName(name) || await NameExistsAsync(organizationId, name))
            return Conflict(new { message = "This custom role name is reserved or already in use." });

        var role = new OrganizationCustomRole(organizationId, name, baseRole);
        db.OrganizationCustomRoles.Add(role);
        AddPermissions(organizationId, role.Id, permissions);
        RecordChange(organizationId, $"Created custom role {role.Name}.");
        await db.SaveChangesAsync();

        var result = new CustomRoleDto(
                role.Id, role.Name, role.BaseRole.ToString(), role.IsActive,
                permissions, role.CreatedAt, role.UpdatedAt);
        return CreatedAtAction(nameof(GetById), new { roleId = role.Id }, result);
    }

    [HttpPut("{roleId:guid}")]
    public async Task<ActionResult<CustomRoleDto>> Update(
        Guid roleId,
        UpdateCustomRoleRequest input)
    {
        if (!TenantClaims.TryGetOrganizationId(User, out var organizationId))
            return Unauthorized();
        if (!TryValidatePermissions(input.Permissions, out var permissions))
            return BadRequest(new { message = "The permission list contains duplicates or unsupported values." });

        var role = await db.OrganizationCustomRoles.SingleOrDefaultAsync(item =>
            item.Id == roleId && item.OrganizationId == organizationId);
        if (role is null)
            return NotFound();

        if (string.IsNullOrWhiteSpace(input.Name))
            return BadRequest(new { message = "A custom role name is required." });
        var name = input.Name.Trim();
        if (IsReservedName(name) ||
            await NameExistsAsync(organizationId, name, roleId))
            return Conflict(new { message = "This custom role name is reserved or already in use." });
        if (!input.IsActive && await db.OrganizationMemberships.AnyAsync(item =>
            item.OrganizationId == organizationId && item.CustomRoleId == role.Id &&
            item.Status == MembershipStatus.Active))
            return Conflict(new { message = "Unassign this role from active members before deactivating it." });

        var oldName = role.Name;
        role.Update(name, role.BaseRole, input.IsActive);
        var roleKey = RoleKey(role);
        var current = await db.OrganizationRolePermissions
            .Where(item => item.OrganizationId == organizationId &&
                item.Role == roleKey)
            .ToListAsync();
        var remaining = permissions.ToHashSet(StringComparer.Ordinal);
        foreach (var existing in current)
        {
            if (!remaining.Remove(existing.Permission))
                db.OrganizationRolePermissions.Remove(existing);
        }
        AddPermissions(organizationId, role.Id, remaining);

        var now = DateTimeOffset.UtcNow;
        await db.AuthSessions
            .Where(item => item.OrganizationId == organizationId &&
                item.RevokedAt == null && item.ExpiresAt > now)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(item => item.RevokedAt, now)
                .SetProperty(item => item.RevokeReason, "custom-role-changed"));
        RecordChange(organizationId,
            $"Updated custom role {oldName} to {role.Name}; active: {role.IsActive}.");
        await db.SaveChangesAsync();

        return Ok(new CustomRoleDto(
            role.Id, role.Name, role.BaseRole.ToString(), role.IsActive,
            permissions, role.CreatedAt, role.UpdatedAt));
    }

    [HttpDelete("{roleId:guid}")]
    public async Task<IActionResult> Delete(Guid roleId)
    {
        if (!TenantClaims.TryGetOrganizationId(User, out var organizationId))
            return Unauthorized();

        var role = await db.OrganizationCustomRoles.SingleOrDefaultAsync(item =>
            item.Id == roleId && item.OrganizationId == organizationId);
        if (role is null)
            return NotFound();
        if (await db.OrganizationMemberships.AnyAsync(item =>
            item.OrganizationId == organizationId && item.CustomRoleId == role.Id))
            return Conflict(new { message = "Unassign this role from all members before deleting it." });

        db.OrganizationRolePermissions.RemoveRange(
            db.OrganizationRolePermissions.Where(item =>
                item.OrganizationId == organizationId && item.Role == RoleKey(role)));
        db.OrganizationCustomRoles.Remove(role);
        RecordChange(organizationId, $"Deleted custom role {role.Name}.");
        await db.SaveChangesAsync();
        return NoContent();
    }

    private void AddPermissions(Guid organizationId, Guid roleId, IEnumerable<string> permissions)
    {
        var roleKey = $"custom:{roleId:N}";
        db.OrganizationRolePermissions.AddRange(permissions.Select(permission =>
            new OrganizationRolePermission
            {
                OrganizationId = organizationId,
                Role = roleKey,
                Permission = permission,
                IsGranted = true
            }));
    }

    private void RecordChange(Guid organizationId, string details)
    {
        if (Guid.TryParse(User.FindFirstValue("sub") ??
                User.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId))
            db.LoginSecurityEvents.Add(AuthSessionService.CreateEvent(
                actorId, organizationId, User.FindFirstValue("email") ?? "",
                HttpContext, LoginSecurityEventType.PermissionChanged, details));
    }

    private async Task<bool> NameExistsAsync(
        Guid organizationId,
        string name,
        Guid? exceptRoleId = null)
    {
        var query = db.OrganizationCustomRoles.Where(item =>
            item.OrganizationId == organizationId &&
            item.Name.ToLower() == name.ToLower());
        if (exceptRoleId is Guid id)
            query = query.Where(item => item.Id != id);
        return await query.AnyAsync();
    }

    private static string RoleKey(OrganizationCustomRole role) => $"custom:{role.Id:N}";

    private static bool IsReservedName(string name) =>
        Enum.GetNames<UserRole>().Any(role =>
            string.Equals(role, name, StringComparison.OrdinalIgnoreCase));

    private static bool TryParseBaseRole(string? value, out UserRole role) =>
        Enum.TryParse(value, true, out role) &&
        role is UserRole.Manager or UserRole.Technician;

    private static bool TryValidatePermissions(
        IReadOnlyList<string>? submitted,
        out string[] permissions)
    {
        permissions = Array.Empty<string>();
        if (submitted is null || submitted.Any(string.IsNullOrWhiteSpace))
            return false;
        var normalized = submitted.Select(item => item.Trim()).ToArray();
        if (normalized.Distinct(StringComparer.Ordinal).Count() != normalized.Length ||
            normalized.Any(permission => !PermissionCatalog.All.Contains(
                permission, StringComparer.Ordinal)))
            return false;
        permissions = normalized;
        return true;
    }
}

public sealed record CreateCustomRoleRequest(
    [param: Required, StringLength(80, MinimumLength = 2)] string Name,
    [param: Required] string BaseRole,
    [param: Required] IReadOnlyList<string> Permissions);

public sealed record UpdateCustomRoleRequest(
    [param: Required, StringLength(80, MinimumLength = 2)] string Name,
    bool IsActive,
    [param: Required] IReadOnlyList<string> Permissions);

public sealed record CustomRoleDto(
    Guid Id, string Name, string BaseRole, bool IsActive,
    IReadOnlyList<string> Permissions, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);
