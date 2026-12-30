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
[Authorize(Roles = "Technician")]
[Authorize(Policy = "permission:workorders.update")]
[Route("api/technician-portal/work-orders")]
public sealed class TechnicianWorkOrdersController(FixPilotDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IEnumerable<TechnicianWorkOrderDto>>> GetWorkOrders()
    {
        var technician = await GetCurrentTechnician();
        if (technician is null)
            return Conflict(new { message = "A technician profile is not linked to this account." });

        var workOrders = await db.ServiceRequests.AsNoTracking()
            .Include(item => item.Customer)
            .Where(item => item.OrganizationId == technician.OrganizationId &&
                item.AssignedTechnicianId == technician.Id &&
                item.Status != RequestStatus.Cancelled)
            .OrderBy(item => item.Status == RequestStatus.Completed)
            .ThenByDescending(item => item.Priority)
            .ThenByDescending(item => item.UpdatedAt)
            .ToListAsync();
        return Ok(workOrders.Select(ToDto));
    }

    [HttpGet("{id:guid}/activity")]
    public async Task<ActionResult<IEnumerable<RequestActivityDto>>> GetActivity(Guid id)
    {
        var technician = await GetCurrentTechnician();
        if (technician is null)
            return Conflict(new { message = "A technician profile is not linked to this account." });

        var assigned = await db.ServiceRequests.AnyAsync(item =>
            item.Id == id && item.OrganizationId == technician.OrganizationId &&
            item.AssignedTechnicianId == technician.Id);
        if (!assigned)
            return NotFound();

        var activities = await db.RequestActivities.AsNoTracking()
            .Where(item => item.ServiceRequestId == id &&
                item.OrganizationId == technician.OrganizationId)
            .OrderBy(item => item.CreatedAt)
            .ToListAsync();
        return Ok(activities.Select(RequestActivityFactory.ToDto));
    }

    [HttpPost("{id:guid}/updates")]
    public async Task<ActionResult<TechnicianWorkOrderDto>> AddProgressUpdate(
        Guid id,
        TechnicianProgressRequest input)
    {
        var technician = await GetCurrentTechnician();
        if (technician is null)
            return Conflict(new { message = "A technician profile is not linked to this account." });
        if (!Enum.TryParse<RequestStatus>(input.Status, true, out var status) ||
            status is not (RequestStatus.InProgress or RequestStatus.OnHold or
                RequestStatus.WaitingForCustomer))
            return BadRequest(new { message = "Select In Progress, On Hold, or Waiting for Customer." });
        if (string.IsNullOrWhiteSpace(input.Note))
            return BadRequest(new { message = "A work update is required." });

        var request = await FindAssignedRequest(id, technician.Id, technician.OrganizationId);
        if (request is null)
            return NotFound();

        var previousStatus = request.Status;
        if (status != previousStatus)
        {
            try
            {
                request.TransitionTo(status);
                if (status is RequestStatus.OnHold or RequestStatus.WaitingForCustomer)
                    request.PauseSla(input.Note, DateTimeOffset.UtcNow);
                else if (status == RequestStatus.InProgress &&
                    request.SlaPausedAt is { } pausedAt)
                {
                    var now = DateTimeOffset.UtcNow;
                    var responseDue = request.ResponseDueAt;
                    var resolutionDue = request.ResolutionDueAt;
                    var pausedMinutes = await BusinessTimeCalculator.DifferenceInMinutesAsync(
                        db, request.OrganizationId, pausedAt, now);
                    request.ResumeSla(now, pausedMinutes);
                    if (responseDue is not null && request.FirstRespondedAt is null)
                        request.ResponseDueAt = await BusinessTimeCalculator.AddMinutesAsync(
                            db, request.OrganizationId, responseDue.Value, pausedMinutes);
                    if (resolutionDue is not null && request.ResolvedAt is null)
                        request.ResolutionDueAt = await BusinessTimeCalculator.AddMinutesAsync(
                            db, request.OrganizationId, resolutionDue.Value, pausedMinutes);
                }
            }
            catch (InvalidOperationException exception)
            {
                return Conflict(new { message = exception.Message });
            }
        }

        db.RequestActivities.Add(RequestActivityFactory.Create(
            User, technician.OrganizationId, request.Id, RequestActivityType.WorkUpdate,
            input.Note, input.CustomerVisible, input.MinutesWorked,
            status == previousStatus ? null : previousStatus,
            status == previousStatus ? null : status));
        await db.SaveChangesAsync();
        return Ok(ToDto(request));
    }

    [HttpPost("{id:guid}/completion")]
    public async Task<ActionResult<TechnicianWorkOrderDto>> SubmitCompletion(
        Guid id,
        TechnicianCompletionRequest input)
    {
        var technician = await GetCurrentTechnician();
        if (technician is null)
            return Conflict(new { message = "A technician profile is not linked to this account." });
        if (string.IsNullOrWhiteSpace(input.CustomerSummary))
            return BadRequest(new { message = "A completion summary is required." });

        var request = await FindAssignedRequest(id, technician.Id, technician.OrganizationId);
        if (request is null)
            return NotFound();

        var previousStatus = request.Status;
        try
        {
            request.SetResolutionSummary(input.CustomerSummary);
            request.TransitionTo(RequestStatus.CompletionSubmitted);
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new { message = exception.Message });
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
        }

        db.RequestActivities.Add(RequestActivityFactory.Create(
            User, technician.OrganizationId, request.Id,
            RequestActivityType.CompletionSubmitted,
            request.ResolutionSummary!, false, input.MinutesWorked,
            previousStatus, RequestStatus.CompletionSubmitted));
        await db.SaveChangesAsync();
        return Ok(ToDto(request));
    }

    private async Task<Technician?> GetCurrentTechnician()
    {
        if (!TenantClaims.TryGetOrganizationId(User, out var organizationId))
            return null;
        var email = User.FindFirst(ClaimTypes.Email)?.Value ??
            User.FindFirst("email")?.Value;
        if (string.IsNullOrWhiteSpace(email))
            return null;

        return await db.Technicians.FirstOrDefaultAsync(item =>
            item.OrganizationId == organizationId &&
            item.Email.ToLower() == email.ToLower());
    }

    private Task<ServiceRequest?> FindAssignedRequest(
        Guid requestId,
        Guid technicianId,
        Guid organizationId) =>
        db.ServiceRequests
            .Include(item => item.Customer)
            .Where(item => item.Id == requestId &&
                item.OrganizationId == organizationId &&
                item.AssignedTechnicianId == technicianId)
            .SingleOrDefaultAsync();

    private static TechnicianWorkOrderDto ToDto(ServiceRequest request) => new(
        request.Id,
        request.Reference,
        request.Title,
        request.Description,
        request.Category,
        request.Status.ToString(),
        request.Priority.ToString(),
        request.CreatedAt,
        request.UpdatedAt,
        request.Customer is null ? null : request.Customer.Name,
        request.ResolutionSummary);
}

public sealed record TechnicianProgressRequest(
    [param: Required] string Status,
    [param: Required, StringLength(2000, MinimumLength = 2)] string Note,
    [param: Range(0, 1440)] int? MinutesWorked,
    bool CustomerVisible);

public sealed record TechnicianCompletionRequest(
    [param: Required, StringLength(2000, MinimumLength = 2)] string CustomerSummary,
    [param: Range(0, 1440)] int? MinutesWorked);

public sealed record TechnicianWorkOrderDto(
    Guid Id,
    string Reference,
    string Title,
    string Description,
    string Category,
    string Status,
    string Priority,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string? Customer,
    string? ResolutionSummary);
