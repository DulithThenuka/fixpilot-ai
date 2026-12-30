using FixPilot.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FixPilot.API.Controllers;

[ApiController]
[Authorize(Policy = "permission:technicians.manage")]
[Route("api/technicians")]
public sealed class TechniciansController(FixPilotDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IEnumerable<TechnicianDto>>> Get()
    {
        var organizationId = GetOrganizationId();
        var items = await db.Technicians.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId)
            .OrderBy(item => item.Name)
            .ToListAsync();
        return Ok(items.Select(item => new TechnicianDto(
            item.Id, item.Name, item.Email, item.Phone, item.Skills, item.IsAvailable)));
    }

    private Guid GetOrganizationId() =>
        Guid.Parse(User.FindFirst("organization_id")?.Value ??
            throw new InvalidOperationException("Organization claim is missing."));
}

public sealed record TechnicianDto(Guid Id, string Name, string Email,
    string Phone, string Skills, bool IsAvailable);
