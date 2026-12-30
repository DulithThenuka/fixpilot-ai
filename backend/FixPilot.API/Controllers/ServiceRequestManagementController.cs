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
[Authorize]
[Route("api/requests")]
public sealed class ServiceRequestManagementController(
    FixPilotDbContext db,
    ServiceRequestManagementService managementService,
    ClamAvFileMalwareScanner malwareScanner) : ControllerBase
{
    [Authorize(Policy = "permission:requests.read")]
    [HttpGet("{id:guid}/duplicates")]
    public async Task<ActionResult<IEnumerable<RequestDuplicateSuggestion>>> GetDuplicates(Guid id)
    {
        var request = await FindRequest(id);
        if (request is null)
            return NotFound();
        return Ok(await managementService.FindDuplicatesAsync(request));
    }

    [Authorize(Policy = "permission:requests.manage")]
    [HttpPost("{id:guid}/duplicate-link")]
    public async Task<IActionResult> LinkDuplicate(Guid id, LinkDuplicateRequest input)
    {
        var organizationId = GetOrganizationId();
        var request = await FindRequest(id);
        var duplicate = await db.ServiceRequests.SingleOrDefaultAsync(item =>
            item.Id == input.DuplicateOfRequestId &&
            item.OrganizationId == organizationId);
        if (request is null || duplicate is null)
            return NotFound();
        if (request.Id == duplicate.Id)
            return BadRequest(new { message = "A request cannot be linked as its own duplicate." });

        request.DuplicateOfRequestId = duplicate.Id;
        request.UpdatedAt = DateTimeOffset.UtcNow;
        db.RequestActivities.Add(CreateActivity(
            request, RequestActivityType.DuplicateLinked,
            $"Linked as a duplicate of {duplicate.Reference}.", false));
        await db.SaveChangesAsync();
        return NoContent();
    }

    [Authorize(Policy = "permission:requests.manage")]
    [HttpDelete("{id:guid}/duplicate-link")]
    public async Task<IActionResult> ClearDuplicateLink(Guid id)
    {
        var request = await FindRequest(id);
        if (request is null)
            return NotFound();
        request.DuplicateOfRequestId = null;
        request.UpdatedAt = DateTimeOffset.UtcNow;
        db.RequestActivities.Add(CreateActivity(
            request, RequestActivityType.DuplicateLinked,
            "Removed the duplicate link.", false));
        await db.SaveChangesAsync();
        return NoContent();
    }

    [Authorize(Policy = "permission:requests.read")]
    [HttpGet("{id:guid}/assignment-suggestions")]
    public async Task<ActionResult<IEnumerable<RequestAssignmentSuggestion>>> GetAssignmentSuggestions(
        Guid id)
    {
        var request = await FindRequest(id);
        if (request is null)
            return NotFound();

        var technicians = await db.Technicians.AsNoTracking()
            .Where(item => item.OrganizationId == request.OrganizationId)
            .OrderBy(item => item.Name)
            .ToListAsync();
        var workCounts = await db.ServiceRequests.AsNoTracking()
            .Where(item => item.OrganizationId == request.OrganizationId &&
                item.AssignedTechnicianId != null &&
                item.Status != RequestStatus.Completed &&
                item.Status != RequestStatus.Cancelled)
            .GroupBy(item => item.AssignedTechnicianId!.Value)
            .Select(group => new { TechnicianId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(item => item.TechnicianId, item => item.Count);
        var categoryWords = request.Category.Split(
            [' ', '-', '_'], StringSplitOptions.RemoveEmptyEntries);
        var suggestions = technicians.Select(technician =>
        {
            var skills = technician.Skills.Split(
                [',', ';'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            var skillMatches = skills.Count(skill =>
                categoryWords.Any(word => skill.Contains(word, StringComparison.OrdinalIgnoreCase)) ||
                request.Title.Contains(skill, StringComparison.OrdinalIgnoreCase));
            var workload = workCounts.GetValueOrDefault(technician.Id);
            return new RequestAssignmentSuggestion(
                technician.Id, technician.Name, technician.IsAvailable && workload < 5,
                skillMatches, workload);
        })
            .OrderByDescending(item => item.IsAvailable)
            .ThenByDescending(item => item.SkillMatchCount)
            .ThenBy(item => item.OpenWorkOrderCount)
            .ThenBy(item => item.TechnicianName)
            .ToArray();
        return Ok(suggestions);
    }

    [Authorize(Policy = "permission:requests.read")]
    [HttpGet("{id:guid}/comments")]
    public async Task<ActionResult<IEnumerable<RequestCommentDto>>> GetComments(Guid id)
    {
        var request = await FindRequest(id);
        if (request is null)
            return NotFound();
        var comments = await db.ServiceRequestComments.AsNoTracking()
            .Where(item => item.OrganizationId == request.OrganizationId &&
                item.ServiceRequestId == id)
            .OrderBy(item => item.CreatedAt)
            .Select(item => ToDto(item))
            .ToListAsync();
        return Ok(comments);
    }

    [Authorize(Policy = "permission:requests.manage")]
    [HttpPost("{id:guid}/comments")]
    public async Task<ActionResult<RequestCommentDto>> AddComment(
        Guid id,
        AddRequestCommentRequest input)
    {
        var request = await FindRequest(id);
        if (request is null)
            return NotFound();
        var comment = CreateComment(request, input.Body, input.CustomerVisible);
        db.ServiceRequestComments.Add(comment);
        db.RequestActivities.Add(CreateActivity(
            request, RequestActivityType.CommentAdded,
            input.CustomerVisible ? "Customer-visible comment added." : "Internal comment added.",
            input.CustomerVisible));
        if (comment.IsCustomerVisible)
            request.FirstRespondedAt ??= comment.CreatedAt;
        await db.SaveChangesAsync();
        return Created(string.Empty, ToDto(comment));
    }

    [Authorize(Policy = "permission:requests.read")]
    [HttpGet("{id:guid}/attachments")]
    public async Task<ActionResult<IEnumerable<RequestAttachmentDto>>> GetAttachments(Guid id)
    {
        var request = await FindRequest(id);
        if (request is null)
            return NotFound();
        var attachments = await db.ServiceRequestAttachments.AsNoTracking()
            .Where(item => item.OrganizationId == request.OrganizationId &&
                item.ServiceRequestId == id)
            .OrderBy(item => item.CreatedAt)
            .Select(item => new RequestAttachmentDto(
                item.Id, item.FileName, item.ContentType, item.SizeBytes, item.CreatedAt))
            .ToListAsync();
        return Ok(attachments);
    }

    [Authorize(Policy = "permission:requests.manage")]
    [HttpPost("{id:guid}/attachments")]
    [RequestSizeLimit(9_000_000)]
    public async Task<ActionResult<RequestAttachmentDto>> UploadAttachment(
        Guid id,
        IFormFile file)
    {
        var request = await FindRequest(id);
        if (request is null)
            return NotFound();
        if (file is null || file.Length is <= 0 or > ServiceRequestManagementService.RequestAttachmentValidator.MaxFileSizeBytes)
            return BadRequest(new { message = "Choose a file up to 8 MB." });

        var validation = await ServiceRequestManagementService.RequestAttachmentValidator.ReadAndValidateAsync(file);
        if (validation.Error is not null)
            return BadRequest(new { message = validation.Error });
        try
        {
            await malwareScanner.EnsureCleanAsync(
                validation.Content!, HttpContext.RequestAborted);
        }
        catch (FileScannerUnavailableException exception)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { message = exception.Message });
        }
        catch (MaliciousFileException exception)
        {
            return BadRequest(new { message = exception.Message });
        }

        var uploadedByUserId = GetUserId();
        var attachment = new ServiceRequestAttachment
        {
            OrganizationId = request.OrganizationId,
            ServiceRequestId = request.Id,
            UploadedByUserId = uploadedByUserId,
            FileName = Path.GetFileName(file.FileName),
            ContentType = validation.ContentType!,
            SizeBytes = file.Length,
            Content = validation.Content!
        };
        db.ServiceRequestAttachments.Add(attachment);
        db.RequestActivities.Add(CreateActivity(
            request, RequestActivityType.AttachmentAdded,
            $"Attachment added: {attachment.FileName}.", false));
        await db.SaveChangesAsync();
        return Created(string.Empty, new RequestAttachmentDto(
            attachment.Id, attachment.FileName, attachment.ContentType,
            attachment.SizeBytes, attachment.CreatedAt));
    }

    [Authorize(Policy = "permission:requests.read")]
    [HttpGet("{id:guid}/attachments/{attachmentId:guid}")]
    public async Task<IActionResult> DownloadAttachment(Guid id, Guid attachmentId)
    {
        var attachment = await FindAttachment(id, attachmentId);
        return attachment is null
            ? NotFound()
            : File(attachment.Content, attachment.ContentType, attachment.FileName);
    }

    [Authorize(Policy = "permission:requests.read")]
    [HttpGet("{id:guid}/attachments/{attachmentId:guid}/preview")]
    public async Task<IActionResult> PreviewAttachment(Guid id, Guid attachmentId)
    {
        var attachment = await FindAttachment(id, attachmentId);
        if (attachment is null)
            return NotFound();
        if (!attachment.ContentType.StartsWith("image/", StringComparison.Ordinal))
            return BadRequest(new { message = "Only image attachments can be previewed." });
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return File(attachment.Content, attachment.ContentType);
    }

    [Authorize(Policy = "permission:requests.manage")]
    [HttpDelete("{id:guid}/attachments/{attachmentId:guid}")]
    public async Task<IActionResult> DeleteAttachment(Guid id, Guid attachmentId)
    {
        var attachment = await FindAttachment(id, attachmentId);
        if (attachment is null)
            return NotFound();
        var request = await FindRequest(id);
        db.ServiceRequestAttachments.Remove(attachment);
        if (request is not null)
            db.RequestActivities.Add(CreateActivity(
                request, RequestActivityType.AttachmentRemoved,
                $"Attachment removed: {attachment.FileName}.", false));
        await db.SaveChangesAsync();
        return NoContent();
    }

    [Authorize(Policy = "permission:requests.manage")]
    [HttpPatch("{id:guid}/priority")]
    public async Task<IActionResult> UpdatePriority(Guid id, UpdateRequestPriorityRequest input)
    {
        var request = await FindRequest(id);
        if (request is null)
            return NotFound();
        if (!Enum.TryParse<RequestPriority>(input.Priority, true, out var priority) ||
            !Enum.IsDefined(priority))
            return BadRequest(new { message = "Select a valid request priority." });

        var previous = request.Priority;
        request.Priority = priority;
        request.UpdatedAt = DateTimeOffset.UtcNow;
        if (request.ResolutionDueAt is not null &&
            request.ResolvedAt is null &&
            request.SlaPausedAt is null)
            await managementService.ApplyInitialSlaAsync(request, request.CreatedAt);
        db.RequestActivities.Add(CreateActivity(
            request, RequestActivityType.PriorityChanged,
            $"Priority changed from {previous} to {priority}. Reason: {input.Reason.Trim()}",
            false));
        await db.SaveChangesAsync();
        return NoContent();
    }

    [Authorize(Policy = "permission:requests.manage")]
    [HttpPatch("{id:guid}/severity")]
    public async Task<IActionResult> UpdateSeverity(Guid id, UpdateRequestSeverityRequest input)
    {
        var request = await FindRequest(id);
        if (request is null)
            return NotFound();
        if (!Enum.TryParse<RequestSeverity>(input.Severity, true, out var severity) ||
            !Enum.IsDefined(severity))
            return BadRequest(new { message = "Select a valid request severity." });

        var previous = request.Severity;
        request.Severity = severity;
        request.UpdatedAt = DateTimeOffset.UtcNow;
        db.RequestActivities.Add(CreateActivity(
            request, RequestActivityType.SeverityChanged,
            $"Severity changed from {previous} to {severity}. Reason: {input.Reason.Trim()}",
            false));
        await db.SaveChangesAsync();
        return NoContent();
    }

    [Authorize(Policy = "permission:requests.manage")]
    [HttpPost("{id:guid}/reopen")]
    public async Task<IActionResult> Reopen(Guid id, RequestReasonRequest input)
    {
        var request = await FindRequest(id);
        if (request is null)
            return NotFound();
        var previousStatus = request.Status;
        try
        {
            request.TransitionTo(RequestStatus.Reopened);
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new { message = exception.Message });
        }

        request.FirstRespondedAt ??= DateTimeOffset.UtcNow;
        await managementService.ApplyInitialSlaAsync(request, DateTimeOffset.UtcNow);
        db.RequestActivities.Add(RequestActivityFactory.Create(
            User, request.OrganizationId, request.Id, RequestActivityType.Reopened,
            input.Reason, false, fromStatus: previousStatus, toStatus: request.Status));
        await db.SaveChangesAsync();
        return NoContent();
    }

    [Authorize(Policy = "permission:requests.manage")]
    [HttpPost("{id:guid}/cancel")]
    public async Task<IActionResult> Cancel(Guid id, RequestReasonRequest input)
    {
        var request = await FindRequest(id);
        if (request is null)
            return NotFound();
        var previousStatus = request.Status;
        try
        {
            request.SetCancellationReason(input.Reason);
            request.TransitionTo(RequestStatus.Cancelled);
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
            User, request.OrganizationId, request.Id, RequestActivityType.Cancelled,
            input.Reason, false, fromStatus: previousStatus, toStatus: request.Status));
        await db.SaveChangesAsync();
        return NoContent();
    }

    [Authorize(Policy = "permission:requests.manage")]
    [HttpPost("{id:guid}/sla/pause")]
    public async Task<IActionResult> PauseSla(Guid id, RequestReasonRequest input)
    {
        var request = await FindRequest(id);
        if (request is null)
            return NotFound();
        try
        {
            request.PauseSla(input.Reason, DateTimeOffset.UtcNow);
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new { message = exception.Message });
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
        db.ServiceRequestSlaEvents.Add(new ServiceRequestSlaEvent
        {
            OrganizationId = request.OrganizationId,
            ServiceRequestId = request.Id,
            Type = "Paused",
            Details = input.Reason.Trim()
        });
        db.RequestActivities.Add(CreateActivity(
            request, RequestActivityType.SlaPaused, input.Reason, false));
        await db.SaveChangesAsync();
        return NoContent();
    }

    [Authorize(Policy = "permission:requests.manage")]
    [HttpPost("{id:guid}/sla/resume")]
    public async Task<IActionResult> ResumeSla(Guid id)
    {
        var request = await FindRequest(id);
        if (request is null)
            return NotFound();
        var now = DateTimeOffset.UtcNow;
        var previousResponseDue = request.ResponseDueAt;
        var previousResolutionDue = request.ResolutionDueAt;
        var pausedMinutes = request.SlaPausedAt is { } pausedAt
            ? await BusinessTimeCalculator.DifferenceInMinutesAsync(
                db, request.OrganizationId, pausedAt, now)
            : 0;
        try
        {
            request.ResumeSla(now, pausedMinutes);
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new { message = exception.Message });
        }
        if (previousResponseDue is not null && request.FirstRespondedAt is null)
            request.ResponseDueAt = await BusinessTimeCalculator.AddMinutesAsync(
                db, request.OrganizationId, previousResponseDue.Value, pausedMinutes);
        if (previousResolutionDue is not null && request.ResolvedAt is null)
            request.ResolutionDueAt = await BusinessTimeCalculator.AddMinutesAsync(
                db, request.OrganizationId, previousResolutionDue.Value, pausedMinutes);
        db.ServiceRequestSlaEvents.Add(new ServiceRequestSlaEvent
        {
            OrganizationId = request.OrganizationId,
            ServiceRequestId = request.Id,
            Type = "Resumed",
            Details = "SLA clock resumed."
        });
        db.RequestActivities.Add(CreateActivity(
            request, RequestActivityType.SlaResumed, "SLA clock resumed.", false));
        await db.SaveChangesAsync();
        return NoContent();
    }

    [Authorize(Policy = "permission:sla.manage")]
    [HttpGet("sla-policies")]
    public async Task<ActionResult<IEnumerable<SlaPolicyDto>>> GetSlaPolicies()
    {
        var policies = await db.ServiceRequestSlaPolicies.AsNoTracking()
            .Where(item => item.OrganizationId == GetOrganizationId())
            .OrderBy(item => item.Priority)
            .Select(item => new SlaPolicyDto(
                item.Priority.ToString(), item.ResponseMinutes,
                item.ResolutionMinutes, item.EscalateAfterMinutes, item.UpdatedAt))
            .ToListAsync();
        return Ok(policies);
    }

    [Authorize(Policy = "permission:sla.manage")]
    [HttpPut("sla-policies/{priority}")]
    public async Task<IActionResult> UpdateSlaPolicy(
        string priority,
        UpdateSlaPolicyRequest input)
    {
        if (!Enum.TryParse<RequestPriority>(priority, true, out var parsedPriority) ||
            !Enum.IsDefined(parsedPriority))
            return BadRequest(new { message = "Select a valid SLA priority." });
        if (input.ResponseMinutes is < 1 or > 525600 ||
            input.ResolutionMinutes < input.ResponseMinutes ||
            input.ResolutionMinutes > 525600 ||
            input.EscalateAfterMinutes is < 1 or > 525600)
            return BadRequest(new { message = "SLA values must be valid minute counts; resolution must not precede response." });

        var organizationId = GetOrganizationId();
        var policy = await db.ServiceRequestSlaPolicies.SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.Priority == parsedPriority);
        if (policy is null)
        {
            policy = new ServiceRequestSlaPolicy
            {
                OrganizationId = organizationId,
                Priority = parsedPriority
            };
            db.ServiceRequestSlaPolicies.Add(policy);
        }
        policy.ResponseMinutes = input.ResponseMinutes;
        policy.ResolutionMinutes = input.ResolutionMinutes;
        policy.EscalateAfterMinutes = input.EscalateAfterMinutes;
        policy.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();
        return NoContent();
    }

    [Authorize(Policy = "permission:analytics.read")]
    [HttpGet("analytics")]
    public async Task<ActionResult<ServiceRequestAnalyticsDto>> GetAnalytics(
        [FromQuery] DateTimeOffset? from,
        [FromQuery] DateTimeOffset? to)
    {
        var end = to ?? DateTimeOffset.UtcNow;
        var start = from ?? end.AddDays(-30);
        if (start >= end || end - start > TimeSpan.FromDays(366))
            return BadRequest(new { message = "Choose a date range of up to 366 days." });

        var organizationId = GetOrganizationId();
        var query = db.ServiceRequests.AsNoTracking().Where(item =>
            item.OrganizationId == organizationId &&
            item.CreatedAt >= start && item.CreatedAt < end);
        var total = await query.CountAsync();
        var open = await query.CountAsync(item =>
            item.Status != RequestStatus.Completed && item.Status != RequestStatus.Cancelled);
        var byStatus = await query.GroupBy(item => item.Status)
            .Select(group => new RequestCountDto(group.Key.ToString(), group.Count()))
            .ToListAsync();
        var categoryRows = await query.GroupBy(item => item.Category)
            .Select(group => new { Name = group.Key, Count = group.Count() })
            .OrderByDescending(item => item.Count)
            .ToListAsync();
        var byCategory = categoryRows.Select(item =>
            new RequestCountDto(item.Name, item.Count)).ToArray();
        var byPriority = await query.GroupBy(item => item.Priority)
            .Select(group => new RequestCountDto(group.Key.ToString(), group.Count()))
            .ToListAsync();
        var bySource = await query.GroupBy(item => item.Source)
            .Select(group => new RequestCountDto(group.Key.ToString(), group.Count()))
            .ToListAsync();
        var responseMinutes = await query
            .Where(item => item.FirstRespondedAt != null)
            .Select(item => (double?)(item.FirstRespondedAt!.Value - item.CreatedAt).TotalMinutes)
            .AverageAsync();
        var resolutionMinutes = await query
            .Where(item => item.ResolvedAt != null)
            .Select(item => (double?)(item.ResolvedAt!.Value - item.CreatedAt).TotalMinutes)
            .AverageAsync();
        var breached = await db.ServiceRequestSlaEvents.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId &&
                item.CreatedAt >= start && item.CreatedAt < end &&
                (item.Type == "ResponseBreach" || item.Type == "ResolutionBreach"))
            .Select(item => item.ServiceRequestId)
            .Distinct()
            .CountAsync();
        var dailyRows = await query.GroupBy(item => item.CreatedAt.Date)
            .Select(group => new { Date = group.Key, Count = group.Count() })
            .OrderBy(item => item.Date)
            .ToListAsync();
        var daily = dailyRows.Select(item => new RequestCountDto(
            item.Date.ToString("yyyy-MM-dd"), item.Count)).ToArray();

        return Ok(new ServiceRequestAnalyticsDto(
            start, end, total, open, breached,
            responseMinutes, resolutionMinutes,
            byStatus, byCategory, byPriority, bySource, daily));
    }

    [Authorize(Policy = "permission:requests.read")]
    [HttpGet("{id:guid}/sla-events")]
    public async Task<ActionResult<IEnumerable<SlaEventDto>>> GetSlaEvents(Guid id)
    {
        var request = await FindRequest(id);
        if (request is null)
            return NotFound();
        return Ok(await db.ServiceRequestSlaEvents.AsNoTracking()
            .Where(item => item.OrganizationId == request.OrganizationId &&
                item.ServiceRequestId == id)
            .OrderBy(item => item.CreatedAt)
            .Select(item => new SlaEventDto(
                item.Type, item.Details, item.EscalationLevel, item.CreatedAt))
            .ToListAsync());
    }

    private Guid GetOrganizationId() =>
        Guid.TryParse(User.FindFirstValue("organization_id"), out var organizationId)
            ? organizationId
            : throw new InvalidOperationException("Organization claim is missing.");

    private Guid? GetUserId() =>
        Guid.TryParse(User.FindFirstValue("sub") ??
            User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)
            ? userId
            : null;

    private async Task<ServiceRequest?> FindRequest(Guid id)
    {
        var request = await db.ServiceRequests.SingleOrDefaultAsync(item =>
            item.Id == id && item.OrganizationId == GetOrganizationId());
        if (request is null || !User.IsInRole("Technician"))
            return request;

        var email = User.FindFirst(ClaimTypes.Email)?.Value ??
            User.FindFirst("email")?.Value;
        if (string.IsNullOrWhiteSpace(email))
            return null;
        var technicianId = await db.Technicians
            .Where(item => item.OrganizationId == request.OrganizationId &&
                item.Email.ToLower() == email.ToLower())
            .Select(item => (Guid?)item.Id)
            .SingleOrDefaultAsync();
        return technicianId == request.AssignedTechnicianId ? request : null;
    }

    private Task<ServiceRequestAttachment?> FindAttachment(Guid requestId, Guid attachmentId) =>
        db.ServiceRequestAttachments.SingleOrDefaultAsync(item =>
            item.Id == attachmentId &&
            item.ServiceRequestId == requestId &&
            item.OrganizationId == GetOrganizationId());

    private ServiceRequestComment CreateComment(
        ServiceRequest request,
        string body,
        bool customerVisible)
    {
        var actorName = User.Identity?.Name ??
            User.FindFirst(ClaimTypes.Email)?.Value ??
            User.FindFirst("email")?.Value ??
            "Workspace user";
        return new ServiceRequestComment
        {
            OrganizationId = request.OrganizationId,
            ServiceRequestId = request.Id,
            AuthorUserId = GetUserId(),
            AuthorName = actorName,
            AuthorRole = User.FindFirst(ClaimTypes.Role)?.Value ?? "Unknown",
            Body = body.Trim(),
            IsCustomerVisible = customerVisible
        };
    }

    private RequestActivity CreateActivity(
        ServiceRequest request,
        RequestActivityType type,
        string message,
        bool customerVisible) =>
        RequestActivityFactory.Create(
            User, request.OrganizationId, request.Id, type,
            message, customerVisible);

    private static RequestCommentDto ToDto(ServiceRequestComment comment) =>
        new(comment.Id, comment.AuthorName, comment.AuthorRole,
            comment.Body, comment.IsCustomerVisible, comment.CreatedAt);

}

public sealed record LinkDuplicateRequest(Guid DuplicateOfRequestId);
public sealed record AddRequestCommentRequest(
    [param: Required, StringLength(4000, MinimumLength = 1)] string Body,
    bool CustomerVisible);
public sealed record RequestCommentDto(
    Guid Id, string AuthorName, string AuthorRole, string Body,
    bool CustomerVisible, DateTimeOffset CreatedAt);
public sealed record RequestAttachmentDto(
    Guid Id, string FileName, string ContentType, long SizeBytes, DateTimeOffset CreatedAt);
public sealed record UpdateRequestPriorityRequest(
    [param: Required] string Priority,
    [param: Required, StringLength(1000, MinimumLength = 2)] string Reason);
public sealed record UpdateRequestSeverityRequest(
    [param: Required] string Severity,
    [param: Required, StringLength(1000, MinimumLength = 2)] string Reason);
public sealed record RequestReasonRequest(
    [param: Required, StringLength(1000, MinimumLength = 2)] string Reason);
public sealed record UpdateSlaPolicyRequest(
    [param: Range(1, 525600)] int ResponseMinutes,
    [param: Range(1, 525600)] int ResolutionMinutes,
    [param: Range(1, 525600)] int EscalateAfterMinutes);
public sealed record SlaPolicyDto(
    string Priority, int ResponseMinutes, int ResolutionMinutes,
    int EscalateAfterMinutes, DateTimeOffset UpdatedAt);
public sealed record RequestCountDto(string Name, int Count);
public sealed record ServiceRequestAnalyticsDto(
    DateTimeOffset From,
    DateTimeOffset To,
    int TotalRequests,
    int OpenRequests,
    int RequestsWithSlaBreach,
    double? AverageResponseMinutes,
    double? AverageResolutionMinutes,
    IReadOnlyList<RequestCountDto> ByStatus,
    IReadOnlyList<RequestCountDto> ByCategory,
    IReadOnlyList<RequestCountDto> ByPriority,
    IReadOnlyList<RequestCountDto> BySource,
    IReadOnlyList<RequestCountDto> DailyVolume);
public sealed record SlaEventDto(
    string Type, string Details, int EscalationLevel, DateTimeOffset CreatedAt);
