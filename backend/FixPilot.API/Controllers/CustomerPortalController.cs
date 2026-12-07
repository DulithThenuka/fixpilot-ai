using System.Security.Claims;
using FixPilot.Domain;
using FixPilot.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FixPilot.API.Controllers;

[ApiController]
[Authorize(Roles = "Customer")]
[Route("api/customer-portal")]
public sealed class CustomerPortalController(FixPilotDbContext db) : ControllerBase
{
    [HttpGet("requests")]
    public async Task<ActionResult<IEnumerable<PortalRequestDto>>> GetRequests()
    {
        var scope = await GetCustomerScope();
        if (scope is null) return NotFound();

        var requests = await db.ServiceRequests.AsNoTracking()
            .Include(item => item.AssignedTechnician)
            .Where(item => item.OrganizationId == scope.OrganizationId &&
                item.CustomerId == scope.CustomerId)
            .OrderByDescending(item => item.CreatedAt)
            .Select(item => new PortalRequestDto(
                item.Id,
                item.Reference,
                item.Title,
                item.Description,
                item.Category,
                item.Status.ToString(),
                item.Priority.ToString(),
                item.CreatedAt,
                item.UpdatedAt,
                item.AssignedTechnician == null ? null : item.AssignedTechnician.Name))
            .ToListAsync();

        return Ok(requests);
    }

    [HttpPost("requests")]
    public async Task<ActionResult<PortalRequestDto>> CreateRequest(PortalCreateRequest input)
    {
        var scope = await GetCustomerScope();
        if (scope is null) return NotFound();

        var request = new ServiceRequest
        {
            OrganizationId = scope.OrganizationId,
            CustomerId = scope.CustomerId,
            Reference = $"SR-{DateTime.UtcNow:yyMMdd}-{Random.Shared.Next(1000, 9999)}",
            Title = input.Title.Trim(),
            Description = input.Description.Trim(),
            Category = AnalyzeCategory(input.Title, input.Description),
            Status = RequestStatus.Triaged,
            Priority = RequestPriority.Medium,
            AiSummary = "AI triage classified this customer request for faster dispatch.",
            AiConfidence = 0.78
        };
        db.ServiceRequests.Add(request);
        await db.SaveChangesAsync();

        return Created(string.Empty, new PortalRequestDto(
            request.Id, request.Reference, request.Title, request.Description,
            request.Category, request.Status.ToString(), request.Priority.ToString(),
            request.CreatedAt, request.UpdatedAt, null));
    }

    [HttpGet("summary")]
    public async Task<ActionResult<CustomerPortalSummary>> GetSummary()
    {
        var scope = await GetCustomerScope();
        if (scope is null) return NotFound();

        var requests = await db.ServiceRequests.AsNoTracking()
            .Where(item => item.OrganizationId == scope.OrganizationId &&
                item.CustomerId == scope.CustomerId)
            .ToListAsync();

        return Ok(new CustomerPortalSummary(
            scope.CustomerName,
            requests.Count,
            requests.Count(item => item.Status is RequestStatus.New or RequestStatus.Triaged),
            requests.Count(item => item.Status is RequestStatus.Assigned or RequestStatus.InProgress),
            requests.Count(item => item.Status == RequestStatus.Completed)));
    }

    private async Task<CustomerScope?> GetCustomerScope()
    {
        var organizationId = Guid.Parse(User.FindFirst("organization_id")?.Value ??
            throw new InvalidOperationException("Organization claim is missing."));
        var email = User.FindFirst("email")?.Value
            ?? User.FindFirst(ClaimTypes.Email)?.Value;
        var customer = await db.Customers.AsNoTracking().FirstOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.Email == email);
        return customer is null
            ? null
            : new CustomerScope(organizationId, customer.Id, customer.Name);
    }

    private static string AnalyzeCategory(string title, string description)
    {
        var text = $"{title} {description}".ToLowerInvariant();
        if (text.Contains("network") || text.Contains("internet") || text.Contains("wifi"))
            return "Networking";
        if (text.Contains("server") || text.Contains("database"))
            return "Infrastructure";
        if (text.Contains("air") || text.Contains("hvac") || text.Contains("temperature"))
            return "HVAC";
        if (text.Contains("camera") || text.Contains("security"))
            return "Security";
        return "General Service";
    }

    private sealed record CustomerScope(Guid OrganizationId, Guid CustomerId, string CustomerName);
}

public sealed record PortalCreateRequest(string Title, string Description);
public sealed record PortalRequestDto(Guid Id, string Reference, string Title,
    string Description, string Category, string Status, string Priority,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, string? AssignedTechnician);
public sealed record CustomerPortalSummary(string CustomerName, int TotalRequests,
    int OpenRequests, int ActiveRequests, int CompletedRequests);
