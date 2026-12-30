using FixPilot.API.Services;
using FixPilot.Domain;
using FixPilot.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations;
using System.Security.Claims;

namespace FixPilot.API.Controllers;

[ApiController]
[Authorize(Roles = "Customer")]
[Authorize(Policy = "permission:portal.requests")]
[Route("api/customer-portal")]
public sealed class CustomerPortalController(
    FixPilotDbContext db,
    ServiceRequestManagementService managementService,
    ClamAvFileMalwareScanner malwareScanner) : ControllerBase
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
                item.RequestType,
                item.Status.ToString(),
                item.Priority.ToString(),
                item.Severity.ToString(),
                item.CreatedAt,
                item.UpdatedAt,
                item.AssignedTechnician == null ? null : item.AssignedTechnician.Name,
                item.Status == RequestStatus.Completed ? item.ResolutionSummary : null,
                item.CustomerSiteId,
                item.ResponseDueAt,
                item.ResolutionDueAt))
            .ToListAsync();

        return Ok(requests);
    }

    [HttpGet("sites")]
    public async Task<ActionResult<IEnumerable<CustomerSite>>> GetSites()
    {
        var scope = await GetCustomerScope();
        if (scope is null)
            return NotFound();
        return Ok(await db.CustomerSites.AsNoTracking()
            .Where(item => item.OrganizationId == scope.OrganizationId &&
                item.CustomerId == scope.CustomerId && item.IsActive)
            .OrderBy(item => item.Name)
            .ToListAsync());
    }

    [HttpGet("notes")]
    public async Task<ActionResult<IEnumerable<CustomerNote>>> GetCustomerVisibleNotes()
    {
        var scope = await GetCustomerScope();
        if (scope is null)
            return NotFound();
        return Ok(await db.CustomerNotes.AsNoTracking()
            .Where(item => item.OrganizationId == scope.OrganizationId &&
                item.CustomerId == scope.CustomerId &&
                item.Visibility == CustomerNoteVisibility.CustomerVisible)
            .OrderByDescending(item => item.CreatedAt)
            .ToListAsync());
    }

    [HttpGet("complaints")]
    public async Task<ActionResult<IEnumerable<PortalComplaintDto>>> GetComplaints()
    {
        var scope = await GetCustomerScope();
        if (scope is null)
            return NotFound();
        var complaints = await db.CustomerComplaints.AsNoTracking()
            .Where(item => item.OrganizationId == scope.OrganizationId &&
                item.CustomerId == scope.CustomerId)
            .OrderByDescending(item => item.CreatedAt)
            .Select(item => new PortalComplaintDto(
                item.Id, item.Reference, item.Category, item.Description,
                item.Priority, item.Status, item.CreatedAt,
                item.Status == CustomerComplaintStatus.Resolved ||
                    item.Status == CustomerComplaintStatus.Closed
                    ? item.Resolution : null))
            .ToListAsync();
        return Ok(complaints);
    }

    [HttpPost("complaints")]
    public async Task<ActionResult<PortalComplaintDto>> CreateComplaint(
        PortalCreateComplaintRequest input)
    {
        var scope = await GetCustomerScope();
        if (scope is null)
            return NotFound();
        if (input.Description.Length > 4000 ||
            !CustomerComplaintCategories.Contains(input.Category, StringComparer.Ordinal))
            return BadRequest(new { message = "Choose a valid complaint category and provide a shorter description." });
        if (!Enum.IsDefined(input.Priority))
            return BadRequest(new { message = "Choose a valid complaint priority." });
        if (input.ServiceRequestId is not null &&
            !await db.ServiceRequests.AnyAsync(item =>
                item.Id == input.ServiceRequestId &&
                item.OrganizationId == scope.OrganizationId &&
                item.CustomerId == scope.CustomerId))
            return BadRequest(new { message = "The linked request does not belong to this customer." });
        if (!TenantClaims.TryGetUserId(User, out var userId))
            return Unauthorized();

        var complaint = new CustomerComplaint
        {
            OrganizationId = scope.OrganizationId,
            CustomerId = scope.CustomerId,
            ServiceRequestId = input.ServiceRequestId,
            Reference = $"CMP-{Guid.NewGuid():N}"[..16].ToUpperInvariant(),
            Category = input.Category,
            Description = input.Description.Trim(),
            Priority = input.Priority
        };
        db.CustomerComplaints.Add(complaint);
        db.CustomerComplaintHistory.Add(new CustomerComplaintHistory
        {
            OrganizationId = scope.OrganizationId,
            ComplaintId = complaint.Id,
            ActorUserId = userId,
            FromStatus = complaint.Status,
            ToStatus = complaint.Status,
            Note = "Complaint submitted through the customer portal."
        });
        await db.SaveChangesAsync();
        return Created(string.Empty, new PortalComplaintDto(
            complaint.Id, complaint.Reference, complaint.Category, complaint.Description,
            complaint.Priority, complaint.Status, complaint.CreatedAt, null));
    }

    [HttpPost("requests/{id:guid}/feedback")]
    public async Task<ActionResult<CustomerFeedback>> SubmitFeedback(
        Guid id,
        PortalFeedbackRequest input)
    {
        var scope = await GetCustomerScope();
        if (scope is null)
            return NotFound();
        if (input.Rating is < 1 or > 5 ||
            input.NetPromoterScore is not null and (< 0 or > 10) ||
            input.Comment?.Length > 2000)
            return BadRequest(new { message = "Rating must be 1–5, NPS must be 0–10, and comments are limited to 2,000 characters." });

        var request = await db.ServiceRequests.SingleOrDefaultAsync(item =>
            item.Id == id && item.OrganizationId == scope.OrganizationId &&
            item.CustomerId == scope.CustomerId);
        if (request is null)
            return NotFound();
        if (request.Status != RequestStatus.Completed)
            return Conflict(new { message = "Feedback is available after a request has been completed." });
        if (await db.CustomerFeedback.AnyAsync(item =>
            item.OrganizationId == scope.OrganizationId && item.ServiceRequestId == id))
            return Conflict(new { message = "Feedback has already been submitted for this request." });
        if (!TenantClaims.TryGetUserId(User, out var userId))
            return Unauthorized();

        var feedback = new CustomerFeedback
        {
            OrganizationId = scope.OrganizationId,
            CustomerId = scope.CustomerId,
            ServiceRequestId = id,
            ContactId = scope.ContactId,
            CreatedByUserId = userId,
            Rating = input.Rating,
            NetPromoterScore = input.NetPromoterScore,
            Comment = CustomerApi.NormalizeOptional(input.Comment)
        };
        db.CustomerFeedback.Add(feedback);
        await db.SaveChangesAsync();
        return Created(string.Empty, feedback);
    }

    [HttpGet("requests/{id:guid}/activity")]
    public async Task<ActionResult<IEnumerable<RequestActivityDto>>> GetRequestActivity(Guid id)
    {
        var scope = await GetCustomerScope();
        if (scope is null)
            return NotFound();

        var belongsToCustomer = await db.ServiceRequests.AnyAsync(item =>
            item.Id == id && item.OrganizationId == scope.OrganizationId &&
            item.CustomerId == scope.CustomerId);
        if (!belongsToCustomer)
            return NotFound();

        var activities = await db.RequestActivities.AsNoTracking()
            .Where(item => item.ServiceRequestId == id &&
                item.OrganizationId == scope.OrganizationId &&
                item.IsCustomerVisible)
            .OrderBy(item => item.CreatedAt)
            .ToListAsync();
        return Ok(activities.Select(RequestActivityFactory.ToDto));
    }

    [HttpGet("requests/{id:guid}/comments")]
    public async Task<ActionResult<IEnumerable<RequestCommentDto>>> GetRequestComments(Guid id)
    {
        var scope = await GetCustomerScope();
        if (scope is null)
            return NotFound();
        if (!await db.ServiceRequests.AnyAsync(item =>
                item.Id == id && item.OrganizationId == scope.OrganizationId &&
                item.CustomerId == scope.CustomerId))
            return NotFound();

        var comments = await db.ServiceRequestComments.AsNoTracking()
            .Where(item => item.OrganizationId == scope.OrganizationId &&
                item.ServiceRequestId == id && item.IsCustomerVisible)
            .OrderBy(item => item.CreatedAt)
            .Select(item => new RequestCommentDto(
                item.Id, item.AuthorName, item.AuthorRole, item.Body,
                item.IsCustomerVisible, item.CreatedAt))
            .ToListAsync();
        return Ok(comments);
    }

    [HttpPost("requests/{id:guid}/comments")]
    public async Task<ActionResult<RequestCommentDto>> AddRequestComment(
        Guid id,
        AddRequestCommentRequest input)
    {
        var scope = await GetCustomerScope();
        if (scope is null || !TenantClaims.TryGetUserId(User, out var userId))
            return NotFound();
        var request = await db.ServiceRequests.SingleOrDefaultAsync(item =>
            item.Id == id && item.OrganizationId == scope.OrganizationId &&
            item.CustomerId == scope.CustomerId);
        if (request is null)
            return NotFound();
        if (request.Status is RequestStatus.Cancelled)
            return Conflict(new { message = "A cancelled request cannot receive comments." });

        var comment = new ServiceRequestComment
        {
            OrganizationId = scope.OrganizationId,
            ServiceRequestId = id,
            AuthorUserId = userId,
            AuthorName = User.Identity?.Name ?? scope.CustomerName,
            AuthorRole = User.FindFirst(ClaimTypes.Role)?.Value ?? "Customer",
            Body = input.Body.Trim(),
            IsCustomerVisible = true
        };
        db.ServiceRequestComments.Add(comment);
        db.RequestActivities.Add(RequestActivityFactory.Create(
            User, scope.OrganizationId, id, RequestActivityType.CommentAdded,
            "Customer added a comment.", true));
        await db.SaveChangesAsync();
        return Created(string.Empty, new RequestCommentDto(
            comment.Id, comment.AuthorName, comment.AuthorRole,
            comment.Body, true, comment.CreatedAt));
    }

    [HttpGet("requests/{id:guid}/attachments")]
    public async Task<ActionResult<IEnumerable<RequestAttachmentDto>>> GetRequestAttachments(Guid id)
    {
        var scope = await GetCustomerScope();
        if (scope is null)
            return NotFound();
        if (!await db.ServiceRequests.AnyAsync(item =>
                item.Id == id && item.OrganizationId == scope.OrganizationId &&
                item.CustomerId == scope.CustomerId))
            return NotFound();

        var attachments = await db.ServiceRequestAttachments.AsNoTracking()
            .Where(item => item.OrganizationId == scope.OrganizationId &&
                item.ServiceRequestId == id)
            .OrderBy(item => item.CreatedAt)
            .Select(item => new RequestAttachmentDto(
                item.Id, item.FileName, item.ContentType, item.SizeBytes, item.CreatedAt))
            .ToListAsync();
        return Ok(attachments);
    }

    [HttpPost("requests/{id:guid}/attachments")]
    [RequestSizeLimit(9_000_000)]
    public async Task<ActionResult<RequestAttachmentDto>> UploadRequestAttachment(
        Guid id,
        IFormFile file)
    {
        var scope = await GetCustomerScope();
        if (scope is null || !TenantClaims.TryGetUserId(User, out var userId))
            return NotFound();
        if (file is null || file.Length is <= 0 or > ServiceRequestManagementService.RequestAttachmentValidator.MaxFileSizeBytes)
            return BadRequest(new { message = "Choose a file up to 8 MB." });
        var request = await db.ServiceRequests.SingleOrDefaultAsync(item =>
            item.Id == id && item.OrganizationId == scope.OrganizationId &&
            item.CustomerId == scope.CustomerId);
        if (request is null)
            return NotFound();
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

        var attachment = new ServiceRequestAttachment
        {
            OrganizationId = scope.OrganizationId,
            ServiceRequestId = id,
            UploadedByUserId = userId,
            FileName = Path.GetFileName(file.FileName),
            ContentType = validation.ContentType!,
            SizeBytes = file.Length,
            Content = validation.Content!
        };
        db.ServiceRequestAttachments.Add(attachment);
        db.RequestActivities.Add(RequestActivityFactory.Create(
            User, scope.OrganizationId, id, RequestActivityType.AttachmentAdded,
            "Customer uploaded an attachment.", true));
        await db.SaveChangesAsync();
        return Created(string.Empty, new RequestAttachmentDto(
            attachment.Id, attachment.FileName, attachment.ContentType,
            attachment.SizeBytes, attachment.CreatedAt));
    }

    [HttpGet("requests/{id:guid}/attachments/{attachmentId:guid}")]
    public async Task<IActionResult> DownloadRequestAttachment(Guid id, Guid attachmentId)
    {
        var scope = await GetCustomerScope();
        if (scope is null)
            return NotFound();
        var attachment = await db.ServiceRequestAttachments.SingleOrDefaultAsync(item =>
            item.Id == attachmentId &&
            item.ServiceRequestId == id &&
            item.OrganizationId == scope.OrganizationId &&
            db.ServiceRequests.Any(request => request.Id == id &&
                request.OrganizationId == scope.OrganizationId &&
                request.CustomerId == scope.CustomerId));
        return attachment is null
            ? NotFound()
            : File(attachment.Content, attachment.ContentType, attachment.FileName);
    }

    [HttpPost("requests/{id:guid}/cancel")]
    public async Task<IActionResult> CancelRequest(Guid id, RequestReasonRequest input)
    {
        var scope = await GetCustomerScope();
        if (scope is null)
            return NotFound();
        var request = await db.ServiceRequests.SingleOrDefaultAsync(item =>
            item.Id == id && item.OrganizationId == scope.OrganizationId &&
            item.CustomerId == scope.CustomerId);
        if (request is null)
            return NotFound();
        if (request.Status is not (RequestStatus.New or RequestStatus.Triaged))
            return Conflict(new { message = "Only requests not yet assigned can be cancelled by a customer." });

        var previousStatus = request.Status;
        try
        {
            request.SetCancellationReason(input.Reason);
            request.TransitionTo(RequestStatus.Cancelled);
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
        db.RequestActivities.Add(RequestActivityFactory.Create(
            User, scope.OrganizationId, id, RequestActivityType.Cancelled,
            input.Reason, true, fromStatus: previousStatus,
            toStatus: RequestStatus.Cancelled));
        await db.SaveChangesAsync();
        return NoContent();
    }

    [HttpPost("requests")]
    public async Task<ActionResult<PortalRequestDto>> CreateRequest(PortalCreateRequest input)
    {
        var scope = await GetCustomerScope();
        if (scope is null) return NotFound();
        if (string.IsNullOrWhiteSpace(input.RequestType) ||
            !(input.RequestType.Equals("Incident", StringComparison.OrdinalIgnoreCase) ||
                input.RequestType.Equals("Service Request", StringComparison.OrdinalIgnoreCase) ||
                input.RequestType.Equals("ServiceRequest", StringComparison.OrdinalIgnoreCase)))
            return BadRequest(new { message = "Choose Incident or Service Request." });
        if (input.CustomerSiteId is not null &&
            !await db.CustomerSites.AnyAsync(item =>
                item.Id == input.CustomerSiteId && item.OrganizationId == scope.OrganizationId &&
                item.CustomerId == scope.CustomerId && item.IsActive))
            return BadRequest(new { message = "Select an active site belonging to this customer." });

        var categories = await db.ServiceCategories.AsNoTracking()
            .Where(item => item.OrganizationId == scope.OrganizationId && item.IsActive)
            .OrderBy(item => item.SortOrder)
            .ToListAsync();
        var analysis = ServiceCategoryClassifier.Classify(
            input.Title, input.Description, categories);
        var request = new ServiceRequest
        {
            OrganizationId = scope.OrganizationId,
            CustomerId = scope.CustomerId,
            CustomerSiteId = input.CustomerSiteId,
            Reference = ServiceRequestManagementService.NewReference(),
            Title = input.Title.Trim(),
            Description = input.Description.Trim(),
            RequestType = input.RequestType.Equals("Incident", StringComparison.OrdinalIgnoreCase)
                ? "Incident"
                : "Service Request",
            Source = RequestSource.CustomerPortal,
            Category = analysis.Category,
            Status = RequestStatus.Triaged,
            Priority = analysis.Priority,
            Severity = analysis.Priority switch
            {
                RequestPriority.Low => RequestSeverity.Low,
                RequestPriority.Medium => RequestSeverity.Moderate,
                RequestPriority.High => RequestSeverity.High,
                _ => RequestSeverity.Critical
            },
            AiSummary = analysis.Summary,
            AiConfidence = analysis.Confidence,
            ClassificationMethod = "Rules"
        };
        await managementService.ApplyInitialSlaAsync(request);
        db.ServiceRequests.Add(request);
        db.RequestActivities.Add(RequestActivityFactory.Create(
            User, scope.OrganizationId, request.Id, RequestActivityType.Submitted,
            "Service request submitted.", true, toStatus: request.Status));
        await db.SaveChangesAsync();

        return Created(string.Empty, new PortalRequestDto(
            request.Id, request.Reference, request.Title, request.Description,
            request.Category, request.RequestType, request.Status.ToString(),
            request.Priority.ToString(), request.Severity.ToString(),
            request.CreatedAt, request.UpdatedAt, null, null,
            request.CustomerSiteId, request.ResponseDueAt, request.ResolutionDueAt));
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
            requests.Count(item => item.Status is RequestStatus.Assigned or
                RequestStatus.InProgress or RequestStatus.OnHold or
                RequestStatus.CompletionSubmitted or RequestStatus.WaitingForCustomer or
                RequestStatus.Reopened),
            requests.Count(item => item.Status == RequestStatus.Completed)));
    }

    private async Task<CustomerScope?> GetCustomerScope()
    {
        if (!TenantClaims.TryGetOrganizationId(User, out var organizationId) ||
            !TenantClaims.TryGetUserId(User, out var userId))
            return null;
        var membership = await db.CustomerPortalMemberships.AsNoTracking()
            .SingleOrDefaultAsync(item => item.OrganizationId == organizationId &&
                item.UserId == userId);
        if (membership is null)
            return null;
        var customer = await db.Customers.AsNoTracking().FirstOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.Id == membership.CustomerId);
        return customer is null
            ? null
            : new CustomerScope(organizationId, customer.Id, customer.Name, membership.ContactId);
    }

    private static readonly string[] CustomerComplaintCategories =
    [
        "Service Quality", "Technician Behaviour", "Delayed Service",
        "Billing Dispute", "Communication Problem", "Equipment Issue", "Other"
    ];

    private sealed record CustomerScope(
        Guid OrganizationId, Guid CustomerId, string CustomerName, Guid? ContactId);
}

public sealed record PortalCreateRequest(
    [param: Required, StringLength(300, MinimumLength = 3)] string Title,
    [param: Required, StringLength(8000, MinimumLength = 5)] string Description,
    Guid? CustomerSiteId = null,
    string RequestType = "Incident");
public sealed record PortalRequestDto(Guid Id, string Reference, string Title,
    string Description, string Category, string RequestType, string Status, string Priority,
    string Severity,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, string? AssignedTechnician,
    string? ResolutionSummary,
    Guid? CustomerSiteId = null,
    DateTimeOffset? ResponseDueAt = null,
    DateTimeOffset? ResolutionDueAt = null);
public sealed record CustomerPortalSummary(string CustomerName, int TotalRequests,
    int OpenRequests, int ActiveRequests, int CompletedRequests);
public sealed record PortalCreateComplaintRequest(
    string Category,
    string Description,
    Guid? ServiceRequestId = null,
    CustomerComplaintPriority Priority = CustomerComplaintPriority.Medium);
public sealed record PortalComplaintDto(
    Guid Id,
    string Reference,
    string Category,
    string Description,
    CustomerComplaintPriority Priority,
    CustomerComplaintStatus Status,
    DateTimeOffset CreatedAt,
    string? Resolution);
public sealed record PortalFeedbackRequest(
    int Rating, int? NetPromoterScore, string? Comment);
