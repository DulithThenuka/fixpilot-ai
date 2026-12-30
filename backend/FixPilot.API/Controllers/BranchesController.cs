using System.ComponentModel.DataAnnotations;
using FixPilot.API.Services;
using FixPilot.Domain;
using FixPilot.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FixPilot.API.Controllers;

[ApiController]
[Authorize(Policy = "permission:organization.read")]
[Route("api/branches")]
public sealed class BranchesController(FixPilotDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IEnumerable<BranchDto>>> Get()
    {
        if (!TryGetScope(out var organizationId, out var membershipId))
            return Unauthorized();

        var membership = await db.OrganizationMemberships.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == membershipId &&
                item.OrganizationId == organizationId &&
                item.Status == MembershipStatus.Active);
        if (membership is null)
            return Unauthorized();

        var query = db.Branches.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId);
        if (!membership.IsAllBranches)
        {
            var allowedBranchIds = db.BranchAccess
                .Where(item => item.MembershipId == membershipId)
                .Select(item => item.BranchId);
            query = query.Where(item => allowedBranchIds.Contains(item.Id));
        }

        var branches = await query.OrderBy(item => item.Name)
            .Select(item => new BranchDto(item.Id, item.Name, item.Code,
                item.Address, item.Phone, item.IsActive, item.CreatedAt))
            .ToListAsync();
        return Ok(branches);
    }

    [HttpPost]
    [Authorize(Roles = "Admin,Owner")]
    [Authorize(Policy = "permission:organization.manage")]
    public async Task<ActionResult<BranchDto>> Create(CreateBranchRequest input)
    {
        if (!TenantClaims.TryGetOrganizationId(User, out var organizationId))
            return Unauthorized();

        var code = input.Code.Trim().ToUpperInvariant();
        if (await db.Branches.AnyAsync(item =>
            item.OrganizationId == organizationId && item.Code == code))
            return Conflict(new { message = "A branch with that code already exists." });

        var branch = new Branch(organizationId, input.Name, code,
            input.Address ?? "", input.Phone ?? "");
        db.Branches.Add(branch);
        await db.SaveChangesAsync();
        return CreatedAtAction(nameof(Get), new BranchDto(
            branch.Id, branch.Name, branch.Code, branch.Address, branch.Phone,
            branch.IsActive, branch.CreatedAt));
    }

    [HttpPut("{id:guid}")]
    [Authorize(Roles = "Admin,Owner")]
    [Authorize(Policy = "permission:organization.manage")]
    public async Task<ActionResult<BranchDto>> Update(Guid id, UpdateBranchRequest input)
    {
        if (!TenantClaims.TryGetOrganizationId(User, out var organizationId))
            return Unauthorized();

        var branch = await db.Branches.SingleOrDefaultAsync(item =>
            item.Id == id && item.OrganizationId == organizationId);
        if (branch is null)
            return NotFound();

        var code = input.Code.Trim().ToUpperInvariant();
        if (await db.Branches.AnyAsync(item =>
            item.OrganizationId == organizationId && item.Id != id && item.Code == code))
            return Conflict(new { message = "A branch with that code already exists." });

        branch.Update(input.Name, code, input.Address ?? "", input.Phone ?? "", input.IsActive);
        await db.SaveChangesAsync();
        return Ok(new BranchDto(branch.Id, branch.Name, branch.Code,
            branch.Address, branch.Phone, branch.IsActive, branch.CreatedAt));
    }

    [HttpDelete("{id:guid}")]
    [Authorize(Roles = "Admin,Owner")]
    [Authorize(Policy = "permission:organization.manage")]
    public async Task<IActionResult> Deactivate(Guid id)
    {
        if (!TenantClaims.TryGetOrganizationId(User, out var organizationId))
            return Unauthorized();

        var branch = await db.Branches.SingleOrDefaultAsync(item =>
            item.Id == id && item.OrganizationId == organizationId);
        if (branch is null)
            return NotFound();

        branch.Deactivate();
        await db.SaveChangesAsync();
        return NoContent();
    }

    private bool TryGetScope(out Guid organizationId, out Guid membershipId)
    {
        organizationId = Guid.Empty;
        membershipId = Guid.Empty;
        return TenantClaims.TryGetOrganizationId(User, out organizationId) &&
            TenantClaims.TryGetMembershipId(User, out membershipId);
    }
}

public sealed record CreateBranchRequest(
    [param: Required, StringLength(200, MinimumLength = 2)] string Name,
    [param: Required, StringLength(40, MinimumLength = 2)] string Code,
    [param: StringLength(500)] string? Address,
    [param: StringLength(50)] string? Phone);

public sealed record UpdateBranchRequest(
    [param: Required, StringLength(200, MinimumLength = 2)] string Name,
    [param: Required, StringLength(40, MinimumLength = 2)] string Code,
    [param: StringLength(500)] string? Address,
    [param: StringLength(50)] string? Phone,
    bool IsActive);

public sealed record BranchDto(
    Guid Id, string Name, string Code, string Address, string Phone,
    bool IsActive, DateTimeOffset CreatedAt);
