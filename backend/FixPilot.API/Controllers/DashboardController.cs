using FixPilot.Domain;
using FixPilot.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FixPilot.API.Controllers;

[ApiController]
[Authorize(Policy = "permission:analytics.read")]
[Route("api/dashboard")]
public sealed class DashboardController(FixPilotDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<DashboardDto>> Get()
    {
        var organizationId = Guid.Parse(
            User.FindFirst("organization_id")?.Value ??
            throw new InvalidOperationException("Organization claim is missing."));

        var requests = await db.ServiceRequests.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId)
            .ToListAsync();

        return Ok(new DashboardDto(
            requests.Count,
            requests.Count(item => item.Status is RequestStatus.New or RequestStatus.Triaged),
            requests.Count(item => item.Status is RequestStatus.Assigned or
                RequestStatus.InProgress or RequestStatus.OnHold or
                RequestStatus.CompletionSubmitted),
            requests.Count(item => item.Status == RequestStatus.Completed),
            requests.Count(item => item.Priority == RequestPriority.Critical),
            await db.Technicians.CountAsync(item =>
                item.OrganizationId == organizationId && item.IsAvailable),
            await db.Customers.CountAsync(item => item.OrganizationId == organizationId)));
    }
}

public sealed record DashboardDto(int TotalRequests, int OpenRequests,
    int ActiveRequests, int CompletedRequests, int CriticalRequests,
    int AvailableTechnicians, int CustomerCount);
