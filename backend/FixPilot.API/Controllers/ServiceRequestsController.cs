using FixPilot.Domain;
using FixPilot.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FixPilot.API.Controllers;

[ApiController]
[Authorize]
[Route("api/requests")]
public sealed class ServiceRequestsController(FixPilotDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IEnumerable<ServiceRequestDto>>> Get()
    {
        var organizationId = GetOrganizationId();
        var requests = await db.ServiceRequests.AsNoTracking()
            .Include(item => item.Customer)
            .Include(item => item.AssignedTechnician)
            .Where(item => item.OrganizationId == organizationId)
            .OrderByDescending(item => item.CreatedAt)
            .ToListAsync();
        return Ok(requests.Select(ToDto));
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ServiceRequestDto>> GetById(Guid id)
    {
        var organizationId = GetOrganizationId();
        var request = await db.ServiceRequests.AsNoTracking()
            .Include(item => item.Customer)
            .Include(item => item.AssignedTechnician)
            .FirstOrDefaultAsync(item => item.Id == id && item.OrganizationId == organizationId);
        return request is null ? NotFound() : Ok(ToDto(request));
    }

    [HttpPost]
    public async Task<ActionResult<ServiceRequestDto>> Create(CreateRequestRequest input)
    {
        var organizationId = GetOrganizationId();
        if (!await db.Customers.AnyAsync(item => item.Id == input.CustomerId && item.OrganizationId == organizationId))
            return BadValidation("The selected customer does not belong to this organization.");

        var analysis = Analyze(input.Title, input.Description);
        var request = new ServiceRequest
        {
            OrganizationId = organizationId,
            CustomerId = input.CustomerId,
            Reference = $"SR-{DateTime.UtcNow:yyMMdd}-{Random.Shared.Next(1000, 9999)}",
            Title = input.Title.Trim(),
            Description = input.Description.Trim(),
            Category = analysis.Category,
            Priority = analysis.Priority,
            Status = RequestStatus.Triaged,
            AiSummary = analysis.Summary,
            AiConfidence = analysis.Confidence
        };
        db.ServiceRequests.Add(request);
        await db.SaveChangesAsync();
        await db.Entry(request).Reference(item => item.Customer).LoadAsync();
        return CreatedAtAction(nameof(GetById), new { id = request.Id }, ToDto(request));
    }

    [HttpPatch("{id:guid}/status")]
    public async Task<ActionResult<ServiceRequestDto>> UpdateStatus(Guid id, UpdateStatusRequest input)
    {
        var organizationId = GetOrganizationId();
        var request = await db.ServiceRequests
            .Include(item => item.Customer)
            .Include(item => item.AssignedTechnician)
            .FirstOrDefaultAsync(item => item.Id == id && item.OrganizationId == organizationId);
        if (request is null) return NotFound();
        if (!Enum.TryParse<RequestStatus>(input.Status, true, out var status))
            return BadValidation("Invalid request status.");
        request.Status = status;
        request.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();
        return Ok(ToDto(request));
    }

    [HttpPatch("{id:guid}/assign")]
    public async Task<ActionResult<ServiceRequestDto>> Assign(Guid id, AssignRequest input)
    {
        var organizationId = GetOrganizationId();
        var request = await db.ServiceRequests
            .Include(item => item.Customer)
            .Include(item => item.AssignedTechnician)
            .FirstOrDefaultAsync(item => item.Id == id && item.OrganizationId == organizationId);
        if (request is null) return NotFound();
        var technician = await db.Technicians.FirstOrDefaultAsync(item =>
            item.Id == input.TechnicianId && item.OrganizationId == organizationId);
        if (technician is null) return BadValidation("Technician not found.");

        request.AssignedTechnicianId = technician.Id;
        request.Status = RequestStatus.Assigned;
        request.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();
        await db.Entry(request).Reference(item => item.AssignedTechnician).LoadAsync();
        return Ok(ToDto(request));
    }

    private Guid GetOrganizationId() =>
        Guid.Parse(User.FindFirst("organization_id")?.Value ??
            throw new InvalidOperationException("Organization claim is missing."));

    private ActionResult BadValidation(string message) =>
        ValidationProblem(new ValidationProblemDetails(
            new Dictionary<string, string[]> { ["request"] = [message] })
        { Status = StatusCodes.Status400BadRequest });

    private static (string Category, RequestPriority Priority, string Summary, double Confidence) Analyze(
        string title, string description)
    {
        var text = $"{title} {description}".ToLowerInvariant();
        var (category, priority, confidence) = text switch
        {
            var value when value.Contains("network") || value.Contains("internet") || value.Contains("wifi") =>
                ("Networking", RequestPriority.High, 0.92),
            var value when value.Contains("server") || value.Contains("database") =>
                ("Infrastructure", RequestPriority.Critical, 0.95),
            var value when value.Contains("air") || value.Contains("hvac") || value.Contains("temperature") =>
                ("HVAC", RequestPriority.Medium, 0.89),
            var value when value.Contains("camera") || value.Contains("security") =>
                ("Security", RequestPriority.Medium, 0.87),
            _ => ("General Service", RequestPriority.Medium, 0.72)
        };
        return (category, priority,
            $"AI classified this as {category} and estimated {priority.ToString().ToLowerInvariant()} priority.",
            confidence);
    }

    private static ServiceRequestDto ToDto(ServiceRequest item) => new(
        item.Id, item.Reference, item.Title, item.Description, item.Category,
        item.Status.ToString(), item.Priority.ToString(), item.CreatedAt, item.UpdatedAt,
        item.AiSummary, item.AiConfidence,
        item.Customer is null ? null : new CustomerSummary(item.Customer.Id, item.Customer.Name),
        item.AssignedTechnician is null ? null :
            new TechnicianSummary(item.AssignedTechnician.Id, item.AssignedTechnician.Name));
}

public sealed record CreateRequestRequest(Guid CustomerId, string Title, string Description);
public sealed record UpdateStatusRequest(string Status);
public sealed record AssignRequest(Guid TechnicianId);
public sealed record CustomerSummary(Guid Id, string Name);
public sealed record TechnicianSummary(Guid Id, string Name);
public sealed record ServiceRequestDto(
    Guid Id, string Reference, string Title, string Description, string Category,
    string Status, string Priority, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt,
    string? AiSummary, double? AiConfidence, CustomerSummary? Customer,
    TechnicianSummary? AssignedTechnician);
