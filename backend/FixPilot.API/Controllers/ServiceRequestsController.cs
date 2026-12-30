using FixPilot.API.Services;
using FixPilot.Domain;
using FixPilot.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations;

namespace FixPilot.API.Controllers;

[ApiController]
[Authorize(Policy = "permission:requests.manage")]
[Route("api/requests")]
public sealed class ServiceRequestsController(
    FixPilotDbContext db,
    ServiceRequestManagementService managementService) : ControllerBase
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

    [HttpGet("{id:guid}/activity")]
    public async Task<ActionResult<IEnumerable<RequestActivityDto>>> GetActivity(Guid id)
    {
        var organizationId = GetOrganizationId();
        if (!await db.ServiceRequests.AnyAsync(item =>
            item.Id == id && item.OrganizationId == organizationId))
            return NotFound();

        var activities = await db.RequestActivities.AsNoTracking()
            .Where(item => item.ServiceRequestId == id &&
                item.OrganizationId == organizationId)
            .OrderBy(item => item.CreatedAt)
            .ToListAsync();
        return Ok(activities.Select(RequestActivityFactory.ToDto));
    }

    [HttpPost]
    public async Task<ActionResult<ServiceRequestDto>> Create(CreateRequestRequest input)
    {
        var organizationId = GetOrganizationId();
        if (!await db.Customers.AnyAsync(item => item.Id == input.CustomerId && item.OrganizationId == organizationId))
            return BadValidation("The selected customer does not belong to this organization.");
        if (input.CustomerSiteId is not null &&
            !await db.CustomerSites.AnyAsync(item =>
                item.Id == input.CustomerSiteId && item.CustomerId == input.CustomerId &&
                item.OrganizationId == organizationId && item.IsActive))
            return BadValidation("The selected site does not belong to this customer.");
        if (string.IsNullOrWhiteSpace(input.RequestType) ||
            !IsSupportedRequestType(input.RequestType))
            return BadValidation("Choose Incident or Service Request.");
        if (!Enum.TryParse<RequestSource>(input.Source, true, out var source) ||
            source is not (RequestSource.Employee or RequestSource.Phone or RequestSource.Email))
            return BadValidation("Choose a supported employee, telephone, or email request source.");

        var categories = await db.ServiceCategories.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId && item.IsActive)
            .OrderBy(item => item.SortOrder)
            .ToListAsync();
        var analysis = ServiceCategoryClassifier.Classify(
            input.Title, input.Description, categories);
        var request = new ServiceRequest
        {
            OrganizationId = organizationId,
            CustomerId = input.CustomerId,
            CustomerSiteId = input.CustomerSiteId,
            Reference = ServiceRequestManagementService.NewReference(),
            Title = input.Title.Trim(),
            Description = input.Description.Trim(),
            RequestType = NormalizeRequestType(input.RequestType),
            Source = source,
            Category = analysis.Category,
            Priority = analysis.Priority,
            Severity = SeverityFromPriority(analysis.Priority),
            Status = RequestStatus.Triaged,
            AiSummary = analysis.Summary,
            AiConfidence = analysis.Confidence,
            ClassificationMethod = "Rules"
        };
        await managementService.ApplyInitialSlaAsync(request);
        db.ServiceRequests.Add(request);
        db.RequestActivities.Add(RequestActivityFactory.Create(
            User, organizationId, request.Id, RequestActivityType.Submitted,
            "Service request submitted.", true, toStatus: request.Status));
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
        if (!Enum.TryParse<RequestStatus>(input.Status, true, out var status) ||
            !Enum.IsDefined(status))
            return BadValidation("Invalid request status.");
        if (status != RequestStatus.Triaged)
            return BadValidation("Only triage can be changed directly. Use the cancellation action with a reason.");

        var previousStatus = request.Status;
        try
        {
            request.TransitionTo(status);
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new { message = exception.Message });
        }

        db.RequestActivities.Add(RequestActivityFactory.Create(
            User, organizationId, request.Id, RequestActivityType.StatusChanged,
            "Request triaged.",
            true, fromStatus: previousStatus, toStatus: status));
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

        var previousStatus = request.Status;
        try
        {
            request.AssignTo(technician.Id);
        }
        catch (ArgumentException exception)
        {
            return BadValidation(exception.Message);
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new { message = exception.Message });
        }

        db.RequestActivities.Add(RequestActivityFactory.Create(
            User, organizationId, request.Id, RequestActivityType.Assigned,
            $"Assigned to {technician.Name}.", true,
            fromStatus: previousStatus, toStatus: RequestStatus.Assigned));
        await db.SaveChangesAsync();
        await db.Entry(request).Reference(item => item.AssignedTechnician).LoadAsync();
        return Ok(ToDto(request));
    }

    [HttpPatch("{id:guid}/close")]
    public async Task<ActionResult<ServiceRequestDto>> Close(Guid id, CloseRequestRequest input)
    {
        var organizationId = GetOrganizationId();
        var request = await db.ServiceRequests
            .Include(item => item.Customer)
            .Include(item => item.AssignedTechnician)
            .FirstOrDefaultAsync(item => item.Id == id && item.OrganizationId == organizationId);
        if (request is null) return NotFound();

        var previousStatus = request.Status;
        try
        {
            request.SetResolutionSummary(input.CustomerSummary);
            request.TransitionTo(RequestStatus.Completed);
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new { message = exception.Message });
        }
        catch (ArgumentException exception)
        {
            return BadValidation(exception.Message);
        }

        db.RequestActivities.Add(RequestActivityFactory.Create(
            User, organizationId, request.Id, RequestActivityType.Completed,
            request.ResolutionSummary!, true,
            fromStatus: previousStatus, toStatus: RequestStatus.Completed));
        await db.SaveChangesAsync();
        return Ok(ToDto(request));
    }

    [HttpPost("{id:guid}/request-rework")]
    public async Task<ActionResult<ServiceRequestDto>> RequestRework(
        Guid id,
        RequestReworkRequest input)
    {
        var organizationId = GetOrganizationId();
        var request = await db.ServiceRequests
            .Include(item => item.Customer)
            .Include(item => item.AssignedTechnician)
            .FirstOrDefaultAsync(item => item.Id == id && item.OrganizationId == organizationId);
        if (request is null) return NotFound();

        var previousStatus = request.Status;
        try
        {
            request.TransitionTo(RequestStatus.InProgress);
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new { message = exception.Message });
        }

        db.RequestActivities.Add(RequestActivityFactory.Create(
            User, organizationId, request.Id, RequestActivityType.StatusChanged,
            input.Reason, false,
            fromStatus: previousStatus, toStatus: RequestStatus.InProgress));
        await db.SaveChangesAsync();
        return Ok(ToDto(request));
    }

    private Guid GetOrganizationId() =>
        Guid.Parse(User.FindFirst("organization_id")?.Value ??
            throw new InvalidOperationException("Organization claim is missing."));

    private ActionResult BadValidation(string message) =>
        ValidationProblem(new ValidationProblemDetails(
            new Dictionary<string, string[]> { ["request"] = [message] })
        { Status = StatusCodes.Status400BadRequest });

    private static ServiceRequestDto ToDto(ServiceRequest item) => new(
        item.Id, item.Reference, item.Title, item.Description, item.Category,
        item.RequestType, item.Source.ToString(), item.Severity.ToString(),
        item.ClassificationMethod, item.DuplicateOfRequestId,
        item.Status.ToString(), item.Priority.ToString(), item.CreatedAt, item.UpdatedAt,
        item.AiSummary, item.AiConfidence, item.ResponseDueAt, item.ResolutionDueAt,
        item.FirstRespondedAt, item.ResolvedAt, item.EscalationLevel,
        item.ResolutionSummary,
        item.Customer is null ? null : new CustomerSummary(item.Customer.Id, item.Customer.Name),
        item.AssignedTechnician is null ? null :
            new TechnicianSummary(item.AssignedTechnician.Id, item.AssignedTechnician.Name),
        item.SlaPausedAt, item.SlaPauseReason, item.SlaPausedMinutes);

    private static bool IsSupportedRequestType(string value) =>
        value.Equals("Incident", StringComparison.OrdinalIgnoreCase) ||
        value.Equals("Service Request", StringComparison.OrdinalIgnoreCase) ||
        value.Equals("ServiceRequest", StringComparison.OrdinalIgnoreCase);

    private static string NormalizeRequestType(string value) =>
        value.Equals("Incident", StringComparison.OrdinalIgnoreCase)
            ? "Incident"
            : "Service Request";

    private static RequestSeverity SeverityFromPriority(RequestPriority priority) =>
        priority switch
        {
            RequestPriority.Low => RequestSeverity.Low,
            RequestPriority.Medium => RequestSeverity.Moderate,
            RequestPriority.High => RequestSeverity.High,
            _ => RequestSeverity.Critical
        };

}

public sealed record CreateRequestRequest(
    Guid CustomerId,
    [param: Required, StringLength(300, MinimumLength = 3)] string Title,
    [param: Required, StringLength(8000, MinimumLength = 5)] string Description,
    Guid? CustomerSiteId = null,
    string RequestType = "Incident",
    string Source = "Employee");
public sealed record UpdateStatusRequest(string Status);
public sealed record AssignRequest(Guid TechnicianId);
public sealed record CloseRequestRequest(
    [param: System.ComponentModel.DataAnnotations.Required]
    [param: System.ComponentModel.DataAnnotations.StringLength(2000, MinimumLength = 2)]
    string CustomerSummary);
public sealed record RequestReworkRequest(
    [param: System.ComponentModel.DataAnnotations.Required]
    [param: System.ComponentModel.DataAnnotations.StringLength(1000, MinimumLength = 2)]
    string Reason);
public sealed record CustomerSummary(Guid Id, string Name);
public sealed record TechnicianSummary(Guid Id, string Name);
public sealed record ServiceRequestDto(
    Guid Id, string Reference, string Title, string Description, string Category,
    string RequestType, string Source, string Severity, string ClassificationMethod,
    Guid? DuplicateOfRequestId,
    string Status, string Priority, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt,
    string? AiSummary, double? AiConfidence, DateTimeOffset? ResponseDueAt,
    DateTimeOffset? ResolutionDueAt, DateTimeOffset? FirstRespondedAt,
    DateTimeOffset? ResolvedAt, int EscalationLevel,
    string? ResolutionSummary, CustomerSummary? Customer,
    TechnicianSummary? AssignedTechnician,
    DateTimeOffset? SlaPausedAt, string? SlaPauseReason, int SlaPausedMinutes);
