using System.ComponentModel.DataAnnotations;
using FixPilot.Domain;
using FixPilot.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FixPilot.API.Controllers;

[ApiController]
[Authorize(Policy = "permission:customers.manage")]
[Route("api/customers/{customerId:guid}/contacts")]
public sealed class CustomerContactsController(FixPilotDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IEnumerable<CustomerContact>>> Get(Guid customerId)
    {
        if (!CustomerApi.TryGetOrganizationId(User, out var organizationId))
            return Unauthorized();
        if (!await CustomerApi.ExistsAsync(db, organizationId, customerId))
            return NotFound();
        return Ok(await db.CustomerContacts.AsNoTracking()
            .Where(item => item.CustomerId == customerId &&
                item.OrganizationId == organizationId && item.IsActive)
            .OrderByDescending(item => item.IsPrimary)
            .ThenBy(item => item.FirstName)
            .ToListAsync());
    }

    [HttpPost]
    public async Task<ActionResult<CustomerContact>> Create(
        Guid customerId,
        CustomerContactInput input)
    {
        if (!CustomerApi.TryGetOrganizationId(User, out var organizationId))
            return Unauthorized();
        if (!await CustomerApi.ExistsAsync(db, organizationId, customerId))
            return NotFound();
        if (!CustomerApi.IsContactChannel(input.PreferredCommunicationMethod))
            return BadRequest(new { message = "Choose a supported contact channel." });
        if (input.IsPrimary)
            await ClearPrimaryContacts(customerId, organizationId);

        var contact = new CustomerContact
        {
            OrganizationId = organizationId,
            CustomerId = customerId,
            FirstName = input.FirstName.Trim(),
            LastName = input.LastName?.Trim() ?? string.Empty,
            JobTitle = CustomerApi.NormalizeOptional(input.JobTitle),
            Department = CustomerApi.NormalizeOptional(input.Department),
            Email = CustomerApi.NormalizeOptional(input.Email)?.ToLowerInvariant(),
            Phone = CustomerApi.NormalizeOptional(input.Phone),
            AlternativePhone = CustomerApi.NormalizeOptional(input.AlternativePhone),
            Role = input.Role.Trim(),
            PreferredCommunicationMethod = input.PreferredCommunicationMethod,
            IsPrimary = input.IsPrimary
        };
        db.CustomerContacts.Add(contact);
        await db.SaveChangesAsync();
        return CreatedAtAction(nameof(Get), new { customerId }, contact);
    }

    [HttpPut("{contactId:guid}")]
    public async Task<ActionResult<CustomerContact>> Update(
        Guid customerId,
        Guid contactId,
        CustomerContactInput input)
    {
        if (!CustomerApi.TryGetOrganizationId(User, out var organizationId))
            return Unauthorized();
        var contact = await db.CustomerContacts.SingleOrDefaultAsync(item =>
            item.Id == contactId && item.CustomerId == customerId &&
            item.OrganizationId == organizationId && item.IsActive);
        if (contact is null)
            return NotFound();
        if (!CustomerApi.IsContactChannel(input.PreferredCommunicationMethod))
            return BadRequest(new { message = "Choose a supported contact channel." });
        if (input.IsPrimary)
            await ClearPrimaryContacts(customerId, organizationId, contactId);

        contact.FirstName = input.FirstName.Trim();
        contact.LastName = input.LastName?.Trim() ?? string.Empty;
        contact.JobTitle = CustomerApi.NormalizeOptional(input.JobTitle);
        contact.Department = CustomerApi.NormalizeOptional(input.Department);
        contact.Email = CustomerApi.NormalizeOptional(input.Email)?.ToLowerInvariant();
        contact.Phone = CustomerApi.NormalizeOptional(input.Phone);
        contact.AlternativePhone = CustomerApi.NormalizeOptional(input.AlternativePhone);
        contact.Role = input.Role.Trim();
        contact.PreferredCommunicationMethod = input.PreferredCommunicationMethod;
        contact.IsPrimary = input.IsPrimary;
        await db.SaveChangesAsync();
        return Ok(contact);
    }

    [HttpDelete("{contactId:guid}")]
    public async Task<IActionResult> Deactivate(Guid customerId, Guid contactId)
    {
        if (!CustomerApi.TryGetOrganizationId(User, out var organizationId))
            return Unauthorized();
        var contact = await db.CustomerContacts.SingleOrDefaultAsync(item =>
            item.Id == contactId && item.CustomerId == customerId &&
            item.OrganizationId == organizationId && item.IsActive);
        if (contact is null)
            return NotFound();
        contact.IsActive = false;
        contact.IsPrimary = false;
        await db.SaveChangesAsync();
        return NoContent();
    }

    private Task ClearPrimaryContacts(Guid customerId, Guid organizationId, Guid? exceptId = null) =>
        db.CustomerContacts
            .Where(item => item.CustomerId == customerId &&
                item.OrganizationId == organizationId && item.IsPrimary &&
                (exceptId == null || item.Id != exceptId))
            .ExecuteUpdateAsync(update => update.SetProperty(item => item.IsPrimary, false));
}

[ApiController]
[Authorize(Policy = "permission:customers.manage")]
[Route("api/customers/{customerId:guid}/sites")]
public sealed class CustomerSitesController(FixPilotDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IEnumerable<CustomerSite>>> Get(Guid customerId)
    {
        if (!CustomerApi.TryGetOrganizationId(User, out var organizationId))
            return Unauthorized();
        if (!await CustomerApi.ExistsAsync(db, organizationId, customerId))
            return NotFound();
        return Ok(await db.CustomerSites.AsNoTracking()
            .Where(item => item.CustomerId == customerId &&
                item.OrganizationId == organizationId && item.IsActive)
            .OrderBy(item => item.Name)
            .ToListAsync());
    }

    [HttpPost]
    public async Task<ActionResult<CustomerSite>> Create(Guid customerId, CustomerSiteInput input)
    {
        if (!CustomerApi.TryGetOrganizationId(User, out var organizationId))
            return Unauthorized();
        if (!await CustomerApi.ExistsAsync(db, organizationId, customerId))
            return NotFound();
        if (!HasValidCoordinates(input.Latitude, input.Longitude))
            return BadRequest(new { message = "Latitude and longitude must be supplied together and within valid ranges." });

        var site = new CustomerSite
        {
            OrganizationId = organizationId,
            CustomerId = customerId,
            Name = input.Name.Trim(),
            Code = CustomerApi.NormalizeOptional(input.Code),
            Address = input.Address.Trim(),
            City = input.City.Trim(),
            Country = input.Country.Trim(),
            ContactPerson = CustomerApi.NormalizeOptional(input.ContactPerson),
            ContactNumber = CustomerApi.NormalizeOptional(input.ContactNumber),
            Latitude = input.Latitude,
            Longitude = input.Longitude,
            OperatingHours = CustomerApi.NormalizeOptional(input.OperatingHours),
            AccessInstructions = CustomerApi.NormalizeOptional(input.AccessInstructions),
            SpecialRequirements = CustomerApi.NormalizeOptional(input.SpecialRequirements)
        };
        db.CustomerSites.Add(site);
        await db.SaveChangesAsync();
        return CreatedAtAction(nameof(Get), new { customerId }, site);
    }

    [HttpPut("{siteId:guid}")]
    public async Task<ActionResult<CustomerSite>> Update(
        Guid customerId,
        Guid siteId,
        CustomerSiteInput input)
    {
        if (!CustomerApi.TryGetOrganizationId(User, out var organizationId))
            return Unauthorized();
        var site = await db.CustomerSites.SingleOrDefaultAsync(item =>
            item.Id == siteId && item.CustomerId == customerId &&
            item.OrganizationId == organizationId && item.IsActive);
        if (site is null)
            return NotFound();
        if (!HasValidCoordinates(input.Latitude, input.Longitude))
            return BadRequest(new { message = "Latitude and longitude must be supplied together and within valid ranges." });

        site.Name = input.Name.Trim();
        site.Code = CustomerApi.NormalizeOptional(input.Code);
        site.Address = input.Address.Trim();
        site.City = input.City.Trim();
        site.Country = input.Country.Trim();
        site.ContactPerson = CustomerApi.NormalizeOptional(input.ContactPerson);
        site.ContactNumber = CustomerApi.NormalizeOptional(input.ContactNumber);
        site.Latitude = input.Latitude;
        site.Longitude = input.Longitude;
        site.OperatingHours = CustomerApi.NormalizeOptional(input.OperatingHours);
        site.AccessInstructions = CustomerApi.NormalizeOptional(input.AccessInstructions);
        site.SpecialRequirements = CustomerApi.NormalizeOptional(input.SpecialRequirements);
        await db.SaveChangesAsync();
        return Ok(site);
    }

    [HttpDelete("{siteId:guid}")]
    public async Task<IActionResult> Deactivate(Guid customerId, Guid siteId)
    {
        if (!CustomerApi.TryGetOrganizationId(User, out var organizationId))
            return Unauthorized();
        var site = await db.CustomerSites.SingleOrDefaultAsync(item =>
            item.Id == siteId && item.CustomerId == customerId &&
            item.OrganizationId == organizationId && item.IsActive);
        if (site is null)
            return NotFound();
        site.IsActive = false;
        await db.SaveChangesAsync();
        return NoContent();
    }

    private static bool HasValidCoordinates(decimal? latitude, decimal? longitude) =>
        (latitude is null && longitude is null) ||
        (latitude is >= -90 and <= 90 && longitude is >= -180 and <= 180);
}

[ApiController]
[Authorize(Policy = "permission:customers.manage")]
[Route("api/customers/{customerId:guid}")]
public sealed class CustomerActivityController(FixPilotDbContext db) : ControllerBase
{
    [HttpGet("notes")]
    public async Task<ActionResult<IEnumerable<CustomerNote>>> GetNotes(Guid customerId)
    {
        if (!await GetOrganizationId(out var organizationId))
            return Unauthorized();
        if (!await CustomerApi.ExistsAsync(db, organizationId, customerId))
            return NotFound();
        return Ok(await db.CustomerNotes.AsNoTracking()
            .Where(item => item.CustomerId == customerId &&
                item.OrganizationId == organizationId)
            .OrderByDescending(item => item.CreatedAt)
            .ToListAsync());
    }

    [HttpPost("notes")]
    public async Task<ActionResult<CustomerNote>> AddNote(Guid customerId, CustomerNoteInput input)
    {
        if (!await GetOrganizationId(out var organizationId))
            return Unauthorized();
        if (!await CustomerApi.ExistsAsync(db, organizationId, customerId))
            return NotFound();
        if (!CustomerApi.TryGetUserId(User, out var userId))
            return Unauthorized();
        if (!Enum.IsDefined(input.Visibility))
            return BadRequest(new { message = "The note visibility is invalid." });
        if (!await RelatedContactAndSiteBelongToCustomer(
            customerId, organizationId, input.ContactId, input.SiteId))
            return BadRequest(new { message = "The selected contact or site does not belong to this customer." });

        var note = new CustomerNote
        {
            OrganizationId = organizationId,
            CustomerId = customerId,
            ContactId = input.ContactId,
            SiteId = input.SiteId,
            CreatedByUserId = userId,
            Body = input.Body.Trim(),
            Visibility = input.Visibility
        };
        db.CustomerNotes.Add(note);
        await db.SaveChangesAsync();
        return CreatedAtAction(nameof(GetNotes), new { customerId }, note);
    }

    [HttpGet("interactions")]
    public async Task<ActionResult<IEnumerable<CustomerInteraction>>> GetInteractions(Guid customerId)
    {
        if (!await GetOrganizationId(out var organizationId))
            return Unauthorized();
        if (!await CustomerApi.ExistsAsync(db, organizationId, customerId))
            return NotFound();
        return Ok(await db.CustomerInteractions.AsNoTracking()
            .Where(item => item.CustomerId == customerId &&
                item.OrganizationId == organizationId)
            .OrderByDescending(item => item.OccurredAt)
            .ToListAsync());
    }

    [HttpPost("interactions")]
    public async Task<ActionResult<CustomerInteraction>> AddInteraction(
        Guid customerId,
        CustomerInteractionInput input)
    {
        if (!await GetOrganizationId(out var organizationId))
            return Unauthorized();
        if (!await CustomerApi.ExistsAsync(db, organizationId, customerId))
            return NotFound();
        if (!CustomerApi.TryGetUserId(User, out var userId))
            return Unauthorized();
        if (!CustomerApi.IsInteractionChannel(input.Channel))
            return BadRequest(new { message = "Choose a supported communication channel." });
        if (!await RelatedContactAndSiteBelongToCustomer(
            customerId, organizationId, input.ContactId, null))
            return BadRequest(new { message = "The selected contact does not belong to this customer." });
        if (input.ServiceRequestId is not null &&
            !await db.ServiceRequests.AnyAsync(item =>
                item.Id == input.ServiceRequestId && item.CustomerId == customerId &&
                item.OrganizationId == organizationId))
            return BadRequest(new { message = "The selected service request does not belong to this customer." });

        var interaction = new CustomerInteraction
        {
            OrganizationId = organizationId,
            CustomerId = customerId,
            ContactId = input.ContactId,
            ServiceRequestId = input.ServiceRequestId,
            CreatedByUserId = userId,
            Channel = input.Channel,
            Subject = input.Subject.Trim(),
            Summary = input.Summary.Trim(),
            Outcome = CustomerApi.NormalizeOptional(input.Outcome),
            OccurredAt = input.OccurredAt ?? DateTimeOffset.UtcNow,
            FollowUpAt = input.FollowUpAt
        };
        db.CustomerInteractions.Add(interaction);
        await db.SaveChangesAsync();
        return CreatedAtAction(nameof(GetInteractions), new { customerId }, interaction);
    }

    [HttpGet("tags")]
    public async Task<ActionResult<IEnumerable<CustomerTag>>> GetTags(Guid customerId)
    {
        if (!await GetOrganizationId(out var organizationId))
            return Unauthorized();
        if (!await CustomerApi.ExistsAsync(db, organizationId, customerId))
            return NotFound();
        var tags = await (
            from assignment in db.CustomerTagAssignments.AsNoTracking()
            join tag in db.CustomerTags.AsNoTracking()
                on new { assignment.TagId, assignment.OrganizationId }
                equals new { TagId = tag.Id, tag.OrganizationId }
            where assignment.CustomerId == customerId &&
                assignment.OrganizationId == organizationId
            orderby tag.Name
            select tag).ToListAsync();
        return Ok(tags);
    }

    [HttpPost("tags")]
    public async Task<ActionResult<CustomerTag>> AddTag(Guid customerId, CustomerTagInput input)
    {
        if (!await GetOrganizationId(out var organizationId))
            return Unauthorized();
        if (!await CustomerApi.ExistsAsync(db, organizationId, customerId))
            return NotFound();
        var name = input.Name.Trim();
        var tag = await db.CustomerTags.SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.Name.ToLower() == name.ToLower());
        if (tag is null)
        {
            tag = new CustomerTag { OrganizationId = organizationId, Name = name };
            db.CustomerTags.Add(tag);
        }
        if (!await db.CustomerTagAssignments.AnyAsync(item =>
            item.OrganizationId == organizationId && item.CustomerId == customerId &&
            item.TagId == tag.Id))
            db.CustomerTagAssignments.Add(new CustomerTagAssignment
            {
                OrganizationId = organizationId,
                CustomerId = customerId,
                TagId = tag.Id
            });
        await db.SaveChangesAsync();
        return Ok(tag);
    }

    [HttpDelete("tags/{tagId:guid}")]
    public async Task<IActionResult> RemoveTag(Guid customerId, Guid tagId)
    {
        if (!await GetOrganizationId(out var organizationId))
            return Unauthorized();
        var assignment = await db.CustomerTagAssignments.SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.CustomerId == customerId &&
            item.TagId == tagId);
        if (assignment is null)
            return NotFound();
        db.CustomerTagAssignments.Remove(assignment);
        await db.SaveChangesAsync();
        return NoContent();
    }

    [HttpGet("feedback")]
    public async Task<ActionResult<IEnumerable<CustomerFeedback>>> GetFeedback(Guid customerId)
    {
        if (!await GetOrganizationId(out var organizationId))
            return Unauthorized();
        if (!await CustomerApi.ExistsAsync(db, organizationId, customerId))
            return NotFound();
        return Ok(await db.CustomerFeedback.AsNoTracking()
            .Where(item => item.CustomerId == customerId &&
                item.OrganizationId == organizationId)
            .OrderByDescending(item => item.CreatedAt)
            .ToListAsync());
    }

    private Task<bool> GetOrganizationId(out Guid organizationId)
    {
        var valid = CustomerApi.TryGetOrganizationId(User, out organizationId);
        return Task.FromResult(valid);
    }

    private async Task<bool> RelatedContactAndSiteBelongToCustomer(
        Guid customerId,
        Guid organizationId,
        Guid? contactId,
        Guid? siteId)
    {
        var contactValid = contactId is null || await db.CustomerContacts.AnyAsync(item =>
            item.Id == contactId && item.CustomerId == customerId &&
            item.OrganizationId == organizationId && item.IsActive);
        var siteValid = siteId is null || await db.CustomerSites.AnyAsync(item =>
            item.Id == siteId && item.CustomerId == customerId &&
            item.OrganizationId == organizationId && item.IsActive);
        return contactValid && siteValid;
    }
}

[ApiController]
[Authorize(Policy = "permission:customers.manage")]
[Route("api/customers/{customerId:guid}/complaints")]
public sealed class CustomerComplaintsController(FixPilotDbContext db) : ControllerBase
{
    private static readonly string[] Categories =
    [
        "Service Quality", "Technician Behaviour", "Delayed Service",
        "Billing Dispute", "Communication Problem", "Equipment Issue", "Other"
    ];

    [HttpGet]
    public async Task<ActionResult<IEnumerable<CustomerComplaint>>> Get(Guid customerId)
    {
        if (!CustomerApi.TryGetOrganizationId(User, out var organizationId))
            return Unauthorized();
        if (!await CustomerApi.ExistsAsync(db, organizationId, customerId))
            return NotFound();
        return Ok(await db.CustomerComplaints.AsNoTracking()
            .Where(item => item.CustomerId == customerId &&
                item.OrganizationId == organizationId)
            .OrderByDescending(item => item.CreatedAt)
            .ToListAsync());
    }

    [HttpPost]
    public async Task<ActionResult<CustomerComplaint>> Create(
        Guid customerId,
        CreateCustomerComplaintRequest input)
    {
        if (!CustomerApi.TryGetOrganizationId(User, out var organizationId))
            return Unauthorized();
        if (!await CustomerApi.ExistsAsync(db, organizationId, customerId))
            return NotFound();
        if (!CustomerApi.TryGetUserId(User, out var userId))
            return Unauthorized();
        if (!Categories.Contains(input.Category, StringComparer.Ordinal))
            return BadRequest(new { message = "Choose a supported complaint category." });
        if (!Enum.IsDefined(input.Priority))
            return BadRequest(new { message = "Choose a valid complaint priority." });
        if (input.ServiceRequestId is not null &&
            !await db.ServiceRequests.AnyAsync(item =>
                item.Id == input.ServiceRequestId && item.CustomerId == customerId &&
                item.OrganizationId == organizationId))
            return BadRequest(new { message = "The linked request does not belong to this customer." });
        if (input.AssignedUserId is not null &&
            !await db.Users.AnyAsync(item =>
                item.Id == input.AssignedUserId && item.OrganizationId == organizationId &&
                item.Role != UserRole.Customer))
            return BadRequest(new { message = "The assigned employee is not in this organization." });

        var complaint = new CustomerComplaint
        {
            OrganizationId = organizationId,
            CustomerId = customerId,
            ServiceRequestId = input.ServiceRequestId,
            AssignedUserId = input.AssignedUserId,
            Reference = $"CMP-{Guid.NewGuid():N}"[..16].ToUpperInvariant(),
            Category = input.Category,
            Description = input.Description.Trim(),
            Priority = input.Priority
        };
        db.CustomerComplaints.Add(complaint);
        db.CustomerComplaintHistory.Add(new CustomerComplaintHistory
        {
            OrganizationId = organizationId,
            ComplaintId = complaint.Id,
            ActorUserId = userId,
            FromStatus = complaint.Status,
            ToStatus = complaint.Status,
            Note = "Complaint submitted."
        });
        await db.SaveChangesAsync();
        return CreatedAtAction(nameof(Get), new { customerId }, complaint);
    }

    [HttpGet("{complaintId:guid}/history")]
    public async Task<ActionResult<IEnumerable<CustomerComplaintHistory>>> GetHistory(
        Guid customerId,
        Guid complaintId)
    {
        if (!CustomerApi.TryGetOrganizationId(User, out var organizationId))
            return Unauthorized();
        if (!await db.CustomerComplaints.AnyAsync(item =>
            item.Id == complaintId && item.CustomerId == customerId &&
            item.OrganizationId == organizationId))
            return NotFound();
        return Ok(await db.CustomerComplaintHistory.AsNoTracking()
            .Where(item => item.ComplaintId == complaintId &&
                item.OrganizationId == organizationId)
            .OrderBy(item => item.CreatedAt)
            .ToListAsync());
    }

    [HttpPatch("{complaintId:guid}/status")]
    public async Task<ActionResult<CustomerComplaint>> UpdateStatus(
        Guid customerId,
        Guid complaintId,
        UpdateCustomerComplaintRequest input)
    {
        if (!CustomerApi.TryGetOrganizationId(User, out var organizationId))
            return Unauthorized();
        if (!CustomerApi.TryGetUserId(User, out var userId))
            return Unauthorized();
        if (!Enum.IsDefined(input.Status))
            return BadRequest(new { message = "The complaint status is invalid." });
        var complaint = await db.CustomerComplaints.SingleOrDefaultAsync(item =>
            item.Id == complaintId && item.CustomerId == customerId &&
            item.OrganizationId == organizationId);
        if (complaint is null)
            return NotFound();

        var previousStatus = complaint.Status;
        try
        {
            complaint.ChangeStatus(input.Status, input.Resolution);
        }
        catch (ArgumentException error)
        {
            return BadRequest(new { message = error.Message });
        }
        catch (InvalidOperationException error)
        {
            return Conflict(new { message = error.Message });
        }

        if (input.AssignedUserId is not null)
        {
            if (!await db.Users.AnyAsync(item =>
                item.Id == input.AssignedUserId && item.OrganizationId == organizationId &&
                item.Role != UserRole.Customer))
                return BadRequest(new { message = "The assigned employee is not in this organization." });
            complaint.AssignedUserId = input.AssignedUserId;
        }
        db.CustomerComplaintHistory.Add(new CustomerComplaintHistory
        {
            OrganizationId = organizationId,
            ComplaintId = complaint.Id,
            ActorUserId = userId,
            FromStatus = previousStatus,
            ToStatus = complaint.Status,
            Note = CustomerApi.NormalizeOptional(input.Note) ?? $"Status changed to {complaint.Status}."
        });
        await db.SaveChangesAsync();
        return Ok(complaint);
    }
}

public sealed record CustomerContactInput(
    [param: Required, StringLength(100, MinimumLength = 1)] string FirstName,
    [param: StringLength(100)] string? LastName,
    [param: StringLength(100)] string? JobTitle,
    [param: StringLength(100)] string? Department,
    [param: EmailAddress, StringLength(320)] string? Email,
    [param: StringLength(50)] string? Phone,
    [param: StringLength(50)] string? AlternativePhone,
    [param: Required, StringLength(40, MinimumLength = 1)] string Role,
    [param: Required, StringLength(40, MinimumLength = 1)] string PreferredCommunicationMethod,
    bool IsPrimary);

public sealed record CustomerSiteInput(
    [param: Required, StringLength(150, MinimumLength = 1)] string Name,
    [param: StringLength(50)] string? Code,
    [param: Required, StringLength(500, MinimumLength = 1)] string Address,
    [param: Required, StringLength(100, MinimumLength = 1)] string City,
    [param: Required, StringLength(100, MinimumLength = 1)] string Country,
    [param: StringLength(200)] string? ContactPerson,
    [param: StringLength(50)] string? ContactNumber,
    decimal? Latitude,
    decimal? Longitude,
    [param: StringLength(300)] string? OperatingHours,
    [param: StringLength(1000)] string? AccessInstructions,
    [param: StringLength(1000)] string? SpecialRequirements);

public sealed record CustomerNoteInput(
    [param: Required, StringLength(4000, MinimumLength = 1)] string Body,
    CustomerNoteVisibility Visibility,
    Guid? ContactId,
    Guid? SiteId);

public sealed record CustomerInteractionInput(
    [param: Required, StringLength(30, MinimumLength = 1)] string Channel,
    [param: Required, StringLength(200, MinimumLength = 1)] string Subject,
    [param: Required, StringLength(4000, MinimumLength = 1)] string Summary,
    [param: StringLength(1000)] string? Outcome,
    DateTimeOffset? OccurredAt,
    DateTimeOffset? FollowUpAt,
    Guid? ContactId,
    Guid? ServiceRequestId);

public sealed record CustomerTagInput(
    [param: Required, StringLength(50, MinimumLength = 1)] string Name);

public sealed record CreateCustomerComplaintRequest(
    [param: Required, StringLength(50, MinimumLength = 1)] string Category,
    [param: Required, StringLength(4000, MinimumLength = 1)] string Description,
    CustomerComplaintPriority Priority,
    Guid? ServiceRequestId,
    Guid? AssignedUserId);

public sealed record UpdateCustomerComplaintRequest(
    CustomerComplaintStatus Status,
    [param: StringLength(4000)] string? Resolution,
    [param: StringLength(2000)] string? Note,
    Guid? AssignedUserId);
