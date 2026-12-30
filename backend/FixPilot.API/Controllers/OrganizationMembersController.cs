using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;
using FixPilot.API.Services;
using FixPilot.Domain;
using FixPilot.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FixPilot.API.Controllers;

[ApiController]
[Authorize]
[Route("api/organization")]
public sealed class OrganizationMembersController(
    FixPilotDbContext db,
    IConfiguration configuration,
    ILogger<OrganizationMembersController> logger)
    : ControllerBase
{
    [HttpGet("members")]
    [Authorize(Policy = "permission:members.manage")]
    public async Task<ActionResult<IEnumerable<OrganizationMemberDto>>> GetMembers()
    {
        if (!TenantClaims.TryGetOrganizationId(User, out var organizationId))
            return Unauthorized();

        var memberships = await db.OrganizationMemberships.AsNoTracking()
            .Include(item => item.User)
            .Include(item => item.CustomRole)
            .Include(item => item.BranchAccess)
            .Where(item => item.OrganizationId == organizationId)
            .OrderBy(item => item.User!.Name)
            .ToListAsync();
        var members = memberships.Select(item => new OrganizationMemberDto(
                item.Id,
                item.User!.Name,
                item.User.Email,
                item.Role.ToString(),
                item.CustomRole?.Name,
                item.CustomRoleId,
                item.Status.ToString(),
                item.IsAllBranches,
                item.BranchAccess.Select(access => access.BranchId).ToArray(),
                item.CreatedAt)).ToArray();
        return Ok(members);
    }

    [HttpPut("members/{membershipId:guid}")]
    [Authorize(Policy = "permission:members.manage")]
    public async Task<ActionResult<OrganizationMemberDto>> UpdateMember(
        Guid membershipId,
        UpdateMemberRequest input)
    {
        if (!TenantClaims.TryGetOrganizationId(User, out var organizationId) ||
            !TenantClaims.TryGetMembershipId(User, out var actorMembershipId))
            return Unauthorized();
        if (!Enum.TryParse<UserRole>(input.Role, true, out var role) ||
            !Enum.TryParse<MembershipStatus>(input.Status, true, out var status) ||
            !Enum.IsDefined(role) || !Enum.IsDefined(status) ||
            role == UserRole.Customer || status == MembershipStatus.Removed)
            return BadRequest(new { message = "Select a supported staff role and membership status." });

        var actor = await db.OrganizationMemberships.SingleOrDefaultAsync(item =>
            item.Id == actorMembershipId && item.OrganizationId == organizationId);
        var membership = await db.OrganizationMemberships
            .Include(item => item.User)
            .Include(item => item.CustomRole)
            .Include(item => item.BranchAccess)
            .SingleOrDefaultAsync(item =>
                item.Id == membershipId && item.OrganizationId == organizationId);
        if (actor is null || membership is null)
            return NotFound();
        if (membership.Role == UserRole.Owner && actor.Role != UserRole.Owner)
            return Forbid();
        if (role == UserRole.Owner && actor.Role != UserRole.Owner)
            return Forbid();

        OrganizationCustomRole? customRole = null;
        if (input.CustomRoleId is Guid customRoleId)
        {
            customRole = await db.OrganizationCustomRoles.SingleOrDefaultAsync(item =>
                item.Id == customRoleId &&
                item.OrganizationId == organizationId &&
                item.IsActive);
            if (customRole is null || customRole.BaseRole != role)
                return BadRequest(new
                {
                    message = "Select an active custom role based on the selected staff role."
                });
        }

        var removingLastAdmin = membership.Status == MembershipStatus.Active &&
            (membership.Role is UserRole.Owner or UserRole.Admin) &&
            (status != MembershipStatus.Active || role is not (UserRole.Owner or UserRole.Admin));
        if (removingLastAdmin && await db.OrganizationMemberships.CountAsync(item =>
            item.OrganizationId == organizationId &&
            item.Status == MembershipStatus.Active &&
            (item.Role == UserRole.Owner || item.Role == UserRole.Admin)) <= 1)
            return Conflict(new { message = "An organization must keep at least one active admin or owner." });

        var branchIds = (input.BranchIds ?? Array.Empty<Guid>()).Distinct().ToArray();
        if (!input.IsAllBranches && branchIds.Length > 0 &&
            await db.Branches.CountAsync(item =>
                item.OrganizationId == organizationId && item.IsActive && branchIds.Contains(item.Id)) != branchIds.Length)
            return BadRequest(new { message = "One or more selected branches are invalid." });

        var previousStatus = membership.Status;
        var previousRole = membership.Role;
        var previousCustomRoleId = membership.CustomRoleId;
        try
        {
            membership.Update(role, status, input.IsAllBranches);
            membership.SetCustomRole(customRole?.Id);
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new { message = exception.Message });
        }

        db.BranchAccess.RemoveRange(membership.BranchAccess);
        if (!input.IsAllBranches)
            db.BranchAccess.AddRange(branchIds.Select(id => new BranchAccess(membership.Id, id)));

        var roleChanged = previousRole != role || previousCustomRoleId != customRole?.Id;
        if ((previousStatus != status || roleChanged) && membership.User is not null)
        {
            if (status != MembershipStatus.Active || roleChanged)
            {
                var now = DateTimeOffset.UtcNow;
                await db.AuthSessions
                    .Where(item => item.MembershipId == membership.Id &&
                        item.RevokedAt == null && item.ExpiresAt > now)
                    .ExecuteUpdateAsync(setters => setters
                        .SetProperty(item => item.RevokedAt, now)
                        .SetProperty(item => item.RevokeReason,
                            status != MembershipStatus.Active
                                ? "membership-suspended"
                                : "membership-role-changed"));
            }

            if (TenantClaims.TryGetUserId(User, out var actorUserId))
                db.LoginSecurityEvents.Add(AuthSessionService.CreateEvent(
                    actorUserId, organizationId, User.FindFirst("email")?.Value ?? "",
                    HttpContext,
                    previousStatus != status
                        ? status == MembershipStatus.Suspended
                            ? LoginSecurityEventType.AccountSuspended
                            : LoginSecurityEventType.AccountReactivated
                        : LoginSecurityEventType.PermissionChanged,
                    $"Organization membership for {membership.User.Email} changed to role {role}, custom role {customRole?.Name ?? "none"}, and status {status}."));
        }

        await db.SaveChangesAsync();
        return Ok(new OrganizationMemberDto(
            membership.Id,
            membership.User!.Name,
            membership.User.Email,
            membership.Role.ToString(),
            customRole?.Name,
            customRole?.Id,
            membership.Status.ToString(),
            membership.IsAllBranches,
            branchIds,
            membership.CreatedAt));
    }

    [HttpGet("invitations")]
    [Authorize(Policy = "permission:members.manage")]
    public async Task<ActionResult<IEnumerable<InvitationDto>>> GetInvitations()
    {
        if (!TenantClaims.TryGetOrganizationId(User, out var organizationId))
            return Unauthorized();

        var invitations = await db.OrganizationInvitations.AsNoTracking()
            .Include(item => item.Branches)
            .Where(item => item.OrganizationId == organizationId)
            .OrderByDescending(item => item.CreatedAt)
            .ToListAsync();
        var result = invitations.Select(item => new InvitationDto(
                item.Id, item.Email, item.Role.ToString(), item.Status.ToString(),
                item.ExpiresAt, item.Branches.Select(branch => branch.BranchId).ToArray())).ToArray();
        return Ok(result);
    }

    [HttpPost("invitations")]
    [Authorize(Policy = "permission:members.manage")]
    public async Task<ActionResult<CreateInvitationResponse>> CreateInvitation(
        CreateInvitationRequest input)
    {
        if (!TenantClaims.TryGetOrganizationId(User, out var organizationId) ||
            !TenantClaims.TryGetUserId(User, out var userId) ||
            !TenantClaims.TryGetMembershipId(User, out var membershipId))
            return Unauthorized();
        if (!Enum.TryParse<UserRole>(input.Role, true, out var role) ||
            role is UserRole.Customer or UserRole.Owner)
            return BadRequest(new { message = "Invitations may be issued to admin, manager, or technician roles." });

        var actor = await db.OrganizationMemberships.SingleOrDefaultAsync(item =>
            item.Id == membershipId && item.OrganizationId == organizationId);
        if (actor is null)
            return Unauthorized();
        if (role == UserRole.Admin && actor.Role != UserRole.Owner)
            return Forbid();

        var email = input.Email.Trim().ToLowerInvariant();
        var existingUser = await db.Users.SingleOrDefaultAsync(item => item.Email == email);
        if (existingUser is not null && await db.OrganizationMemberships.AnyAsync(item =>
            item.UserId == existingUser.Id && item.OrganizationId == organizationId))
            return Conflict(new { message = "This person already has a membership in the organization." });

        if (await db.OrganizationInvitations.AnyAsync(item =>
            item.OrganizationId == organizationId &&
            item.Email == email &&
            item.Status == InvitationStatus.Pending &&
            item.ExpiresAt > DateTimeOffset.UtcNow))
            return Conflict(new { message = "A pending invitation already exists for this email." });

        var branchIds = (input.BranchIds ?? Array.Empty<Guid>()).Distinct().ToArray();
        if (branchIds.Length > 0 &&
            await db.Branches.CountAsync(item =>
                item.OrganizationId == organizationId && item.IsActive && branchIds.Contains(item.Id)) != branchIds.Length)
            return BadRequest(new { message = "One or more selected branches are invalid." });

        var token = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        var tokenHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
        var invitation = new OrganizationInvitation(
            organizationId, userId, email, role, tokenHash, DateTimeOffset.UtcNow.AddDays(7));
        db.OrganizationInvitations.Add(invitation);
        db.InvitationBranches.AddRange(branchIds.Select(id =>
            new InvitationBranch(invitation.Id, id)));

        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException exception)
        {
            logger.LogWarning(exception, "Could not create an organization invitation.");
            return Conflict(new { message = "An invitation could not be created for this email." });
        }

        var frontendOrigin = configuration["Frontend:Origin"] ?? $"{Request.Scheme}://{Request.Host}";
        var acceptUrl = $"{frontendOrigin.TrimEnd('/')}/?invite={Uri.EscapeDataString(token)}";
        return Ok(new CreateInvitationResponse(
            invitation.Id, email, role.ToString(), invitation.ExpiresAt, token, acceptUrl));
    }

    [HttpDelete("invitations/{id:guid}")]
    [Authorize(Policy = "permission:members.manage")]
    public async Task<IActionResult> RevokeInvitation(Guid id)
    {
        if (!TenantClaims.TryGetOrganizationId(User, out var organizationId))
            return Unauthorized();
        var invitation = await db.OrganizationInvitations.SingleOrDefaultAsync(item =>
            item.Id == id && item.OrganizationId == organizationId);
        if (invitation is null)
            return NotFound();

        try
        {
            invitation.Revoke();
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new { message = exception.Message });
        }

        await db.SaveChangesAsync();
        return NoContent();
    }
}

public sealed record UpdateMemberRequest(
    [param: Required] string Role,
    [param: Required] string Status,
    bool IsAllBranches,
    Guid[]? BranchIds = null,
    Guid? CustomRoleId = null);

public sealed record CreateInvitationRequest(
    [param: Required, EmailAddress, StringLength(320)] string Email,
    [param: Required] string Role,
    Guid[]? BranchIds = null);

public sealed record OrganizationMemberDto(
    Guid Id, string Name, string Email, string Role, string? CustomRoleName,
    Guid? CustomRoleId, string Status, bool IsAllBranches,
    Guid[] BranchIds, DateTimeOffset CreatedAt);

public sealed record InvitationDto(
    Guid Id, string Email, string Role, string Status,
    DateTimeOffset ExpiresAt, Guid[] BranchIds);

public sealed record CreateInvitationResponse(
    Guid Id, string Email, string Role, DateTimeOffset ExpiresAt,
    string Token, string AcceptUrl);
