using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using FixPilot.Domain;
using FixPilot.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FixPilot.API.Controllers;

[ApiController]
[Authorize(Policy = "permission:customers.manage")]
[Route("api/customers")]
public sealed class CustomersController(FixPilotDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<CustomerPage>> Get(
        [FromQuery] string? search,
        [FromQuery] CustomerType? type,
        [FromQuery] CustomerStatus? status,
        [FromQuery] string? industry,
        [FromQuery] string? tag,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 25)
    {
        if (!CustomerApi.TryGetOrganizationId(User, out var organizationId))
            return Unauthorized();
        if (page < 1 || pageSize is < 1 or > 100)
            return BadRequest(new { message = "Page must be positive and page size must be between 1 and 100." });

        var query = db.Customers.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(item => item.Name.ToLower().Contains(term) ||
                (item.Email != null && item.Email.ToLower().Contains(term)) ||
                item.Reference.ToLower().Contains(term));
        }
        if (type is not null)
            query = query.Where(item => item.Type == type);
        if (status is not null)
            query = query.Where(item => item.Status == status);
        if (!string.IsNullOrWhiteSpace(industry))
        {
            var industryTerm = industry.Trim().ToLowerInvariant();
            query = query.Where(item => item.Industry != null &&
                item.Industry.ToLower() == industryTerm);
        }
        if (!string.IsNullOrWhiteSpace(tag))
        {
            var tagTerm = tag.Trim().ToLowerInvariant();
            query = query.Where(item => db.CustomerTagAssignments.Any(assignment =>
                assignment.CustomerId == item.Id && assignment.OrganizationId == organizationId &&
                db.CustomerTags.Any(customerTag => customerTag.Id == assignment.TagId &&
                    customerTag.OrganizationId == organizationId &&
                    customerTag.Name.ToLower() == tagTerm)));
        }

        var total = await query.CountAsync();
        var customers = await query.OrderBy(item => item.Name)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
        .Select(item => new CustomerDto(
            item.Id, item.Reference, (int)item.Type, item.Name, item.Email,
            item.Phone, item.Address, item.BillingAddress, item.Industry,
            (int)item.Status, item.PreferredLanguage,
            item.PreferredCommunicationMethod, item.CreatedAt))
            .ToListAsync();
        return Ok(new CustomerPage(customers, total, page, pageSize));
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<CustomerDto>> GetById(Guid id)
    {
        if (!CustomerApi.TryGetOrganizationId(User, out var organizationId))
            return Unauthorized();
        var customer = await db.Customers.AsNoTracking()
            .Where(item => item.Id == id && item.OrganizationId == organizationId)
            .Select(item => new CustomerDto(
                item.Id, item.Reference, (int)item.Type, item.Name, item.Email,
                item.Phone, item.Address, item.BillingAddress, item.Industry,
                (int)item.Status, item.PreferredLanguage,
                item.PreferredCommunicationMethod, item.CreatedAt))
            .SingleOrDefaultAsync();
        return customer is null ? NotFound() : Ok(customer);
    }

    [HttpPost]
    public async Task<ActionResult<CustomerCreateResult>> Create(CreateCustomerRequest input)
    {
        if (!CustomerApi.TryGetOrganizationId(User, out var organizationId))
            return Unauthorized();
        if (!Enum.IsDefined(input.Type))
            return BadRequest(new { message = "Choose Individual or Corporate." });

        var name = input.Name.Trim();
        var email = CustomerApi.NormalizeOptional(input.Email);
        var phone = CustomerApi.NormalizeOptional(input.Phone);
        var duplicates = await FindPossibleDuplicates(organizationId, name, email, phone);
        if (duplicates.Count > 0 && !input.ConfirmPotentialDuplicate)
            return Conflict(new CustomerDuplicateConflict(
                "Possible matching customers were found. Review them before confirming this record.",
                duplicates));

        var customer = new Customer
        {
            OrganizationId = organizationId,
            Reference = CustomerApi.NewReference(),
            Type = input.Type,
            Name = name,
            Email = email,
            Phone = phone,
            Address = input.Address.Trim(),
            BillingAddress = CustomerApi.NormalizeOptional(input.BillingAddress),
            Industry = CustomerApi.NormalizeOptional(input.Industry),
            PreferredLanguage = CustomerApi.NormalizeOptional(input.PreferredLanguage),
            PreferredCommunicationMethod =
                CustomerApi.NormalizeOptional(input.PreferredCommunicationMethod)
        };
        db.Customers.Add(customer);
        await db.SaveChangesAsync();
        return CreatedAtAction(nameof(GetById), new { id = customer.Id },
            new CustomerCreateResult(CustomerApi.ToDto(customer), []));
    }

    [HttpPut("{id:guid}")]
    public async Task<ActionResult<CustomerCreateResult>> Update(
        Guid id,
        UpdateCustomerRequest input)
    {
        if (!CustomerApi.TryGetOrganizationId(User, out var organizationId))
            return Unauthorized();
        if (!Enum.IsDefined(input.Type))
            return BadRequest(new { message = "Choose Individual or Corporate." });

        var customer = await db.Customers.SingleOrDefaultAsync(item =>
            item.Id == id && item.OrganizationId == organizationId);
        if (customer is null)
            return NotFound();

        var name = input.Name.Trim();
        var email = CustomerApi.NormalizeOptional(input.Email);
        var phone = CustomerApi.NormalizeOptional(input.Phone);
        var duplicates = await FindPossibleDuplicates(organizationId, name, email, phone, id);
        if (duplicates.Count > 0 && !input.ConfirmPotentialDuplicate)
            return Conflict(new CustomerDuplicateConflict(
                "Possible matching customers were found. Review them before confirming this record.",
                duplicates));

        customer.Type = input.Type;
        customer.Name = name;
        customer.Email = email;
        customer.Phone = phone;
        customer.Address = input.Address.Trim();
        customer.BillingAddress = CustomerApi.NormalizeOptional(input.BillingAddress);
        customer.Industry = CustomerApi.NormalizeOptional(input.Industry);
        customer.PreferredLanguage = CustomerApi.NormalizeOptional(input.PreferredLanguage);
        customer.PreferredCommunicationMethod =
            CustomerApi.NormalizeOptional(input.PreferredCommunicationMethod);
        await db.SaveChangesAsync();
        return Ok(new CustomerCreateResult(CustomerApi.ToDto(customer), duplicates));
    }

    [HttpPatch("{id:guid}/status")]
    public async Task<ActionResult<CustomerDto>> UpdateStatus(
        Guid id,
        UpdateCustomerStatusRequest input)
    {
        if (!CustomerApi.TryGetOrganizationId(User, out var organizationId))
            return Unauthorized();
        if (!Enum.IsDefined(input.Status))
            return BadRequest(new { message = "Choose a valid customer status." });
        var customer = await db.Customers.SingleOrDefaultAsync(item =>
            item.Id == id && item.OrganizationId == organizationId);
        if (customer is null)
            return NotFound();

        customer.Status = input.Status;
        await db.SaveChangesAsync();
        return Ok(CustomerApi.ToDto(customer));
    }

    [HttpGet("{id:guid}/history")]
    public async Task<ActionResult<IEnumerable<CustomerServiceHistoryDto>>> GetServiceHistory(Guid id)
    {
        if (!CustomerApi.TryGetOrganizationId(User, out var organizationId))
            return Unauthorized();
        if (!await db.Customers.AnyAsync(item =>
            item.Id == id && item.OrganizationId == organizationId))
            return NotFound();

        var history = await db.ServiceRequests.AsNoTracking()
            .Where(item => item.CustomerId == id && item.OrganizationId == organizationId)
            .OrderByDescending(item => item.CreatedAt)
            .Select(item => new CustomerServiceHistoryDto(
                item.Id, item.Reference, item.Title, item.Category, item.Status,
                item.Priority, item.CreatedAt, item.UpdatedAt, item.ResolutionSummary))
            .ToListAsync();
        return Ok(history);
    }

    [HttpGet("{id:guid}/portal-access")]
    public async Task<ActionResult<IEnumerable<CustomerPortalAccessDto>>> GetPortalAccess(Guid id)
    {
        if (!CustomerApi.TryGetOrganizationId(User, out var organizationId))
            return Unauthorized();
        if (!await CustomerApi.ExistsAsync(db, organizationId, id))
            return NotFound();
        var access = await (
            from membership in db.CustomerPortalMemberships.AsNoTracking()
            join user in db.Users.AsNoTracking()
                on new { membership.UserId, membership.OrganizationId }
                equals new { UserId = user.Id, user.OrganizationId }
            where membership.CustomerId == id &&
                membership.OrganizationId == organizationId
            orderby user.Name
            select new CustomerPortalAccessDto(
                user.Id, user.Name, user.Email, membership.ContactId))
            .ToListAsync();
        return Ok(access);
    }

    [HttpPost("{id:guid}/portal-access")]
    public async Task<ActionResult<CustomerPortalAccessDto>> GrantPortalAccess(
        Guid id,
        CustomerPortalAccessRequest input)
    {
        if (!CustomerApi.TryGetOrganizationId(User, out var organizationId))
            return Unauthorized();
        var customer = await db.Customers.SingleOrDefaultAsync(item =>
            item.Id == id && item.OrganizationId == organizationId);
        if (customer is null)
            return NotFound();
        var user = await db.Users.SingleOrDefaultAsync(item =>
            item.Id == input.UserId && item.OrganizationId == organizationId &&
            item.Role == UserRole.Customer);
        if (user is null)
            return BadRequest(new { message = "Portal access can only be granted to a customer login in this organization." });

        if (input.ContactId is null)
        {
            if (!string.Equals(customer.Email, user.Email, StringComparison.OrdinalIgnoreCase))
                return BadRequest(new { message = "Link a matching customer contact before granting portal access." });
        }
        else
        {
            var contactMatches = await db.CustomerContacts.AnyAsync(item =>
                item.Id == input.ContactId && item.CustomerId == id &&
                item.OrganizationId == organizationId && item.IsActive &&
                item.Email != null &&
                item.Email.ToLower() == user.Email.ToLower());
            if (!contactMatches)
                return BadRequest(new { message = "The selected contact must belong to this customer and match the login email." });
        }
        if (await db.CustomerPortalMemberships.AnyAsync(item =>
            item.UserId == input.UserId && item.OrganizationId == organizationId))
            return Conflict(new { message = "This customer login already has portal access." });

        db.CustomerPortalMemberships.Add(new CustomerPortalMembership
        {
            OrganizationId = organizationId,
            CustomerId = id,
            UserId = input.UserId,
            ContactId = input.ContactId
        });
        await db.SaveChangesAsync();
        return CreatedAtAction(nameof(GetPortalAccess), new { id },
            new CustomerPortalAccessDto(user.Id, user.Name, user.Email, input.ContactId));
    }

    [HttpDelete("{id:guid}/portal-access/{userId:guid}")]
    public async Task<IActionResult> RevokePortalAccess(Guid id, Guid userId)
    {
        if (!CustomerApi.TryGetOrganizationId(User, out var organizationId))
            return Unauthorized();
        var membership = await db.CustomerPortalMemberships.SingleOrDefaultAsync(item =>
            item.CustomerId == id && item.UserId == userId &&
            item.OrganizationId == organizationId);
        if (membership is null)
            return NotFound();
        db.CustomerPortalMemberships.Remove(membership);
        await db.SaveChangesAsync();
        return NoContent();
    }

    private async Task<List<CustomerDuplicateDto>> FindPossibleDuplicates(
        Guid organizationId,
        string name,
        string? email,
        string? phone,
        Guid? excludeId = null)
    {
        var normalizedName = name.ToLowerInvariant();
        var normalizedEmail = email?.ToLowerInvariant();
        var normalizedPhone = phone?.Replace(" ", string.Empty).ToLowerInvariant();
        var matches = await db.Customers.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId &&
                (excludeId == null || item.Id != excludeId) &&
                ((normalizedEmail != null && item.Email != null &&
                    item.Email.ToLower() == normalizedEmail) ||
                 (item.Name.ToLower() == normalizedName &&
                    (normalizedPhone == null || item.Phone == null ||
                     item.Phone.Replace(" ", "").ToLower() == normalizedPhone))))
            .OrderBy(item => item.Name)
            .Take(5)
            .Select(item => new CustomerDuplicateDto(
                item.Id, item.Reference, item.Name, item.Email, item.Phone))
            .ToListAsync();
        return matches;
    }
}

public static class CustomerApi
{
    private static readonly string[] ContactChannels =
        ["Email", "Phone", "SMS", "WhatsApp", "In-App Message"];
    private static readonly string[] InteractionChannels =
        ["Email", "Phone Call", "In-App Message", "SMS", "WhatsApp", "Meeting"];

    public static bool TryGetOrganizationId(ClaimsPrincipal principal, out Guid organizationId) =>
        Guid.TryParse(principal.FindFirst("organization_id")?.Value, out organizationId);

    public static bool TryGetUserId(ClaimsPrincipal principal, out Guid userId) =>
        Guid.TryParse(principal.FindFirst("sub")?.Value ??
            principal.FindFirst(ClaimTypes.NameIdentifier)?.Value, out userId);

    public static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    public static bool IsContactChannel(string value) =>
        ContactChannels.Contains(value, StringComparer.Ordinal);

    public static bool IsInteractionChannel(string value) =>
        InteractionChannels.Contains(value, StringComparer.Ordinal);

    public static Task<bool> ExistsAsync(
        FixPilotDbContext db,
        Guid organizationId,
        Guid customerId) =>
        db.Customers.AnyAsync(item =>
            item.Id == customerId && item.OrganizationId == organizationId);

    public static string NewReference() => $"CUS-{Guid.NewGuid():N}"[..16].ToUpperInvariant();

    public static CustomerDto ToDto(Customer item) => new(
        item.Id, item.Reference, (int)item.Type, item.Name, item.Email, item.Phone,
        item.Address, item.BillingAddress, item.Industry, (int)item.Status,
        item.PreferredLanguage, item.PreferredCommunicationMethod, item.CreatedAt);
}

public sealed record CustomerPage(
    IReadOnlyList<CustomerDto> Items,
    int TotalCount,
    int Page,
    int PageSize);

public sealed record CustomerDto(
    Guid Id,
    string Reference,
    int Type,
    string Name,
    string? Email,
    string? Phone,
    string Address,
    string? BillingAddress,
    string? Industry,
    int Status,
    string? PreferredLanguage,
    string? PreferredCommunicationMethod,
    DateTimeOffset CreatedAt);

public sealed record CustomerDuplicateDto(
    Guid Id, string Reference, string Name, string? Email, string? Phone);

public sealed record CustomerDuplicateConflict(
    string Message, IReadOnlyList<CustomerDuplicateDto> Duplicates);

public sealed record CustomerCreateResult(
    CustomerDto Customer, IReadOnlyList<CustomerDuplicateDto> PossibleDuplicates);

public sealed record CustomerServiceHistoryDto(
    Guid Id,
    string Reference,
    string Title,
    string Category,
    RequestStatus Status,
    RequestPriority Priority,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string? ResolutionSummary);

public sealed record CustomerPortalAccessDto(
    Guid UserId, string Name, string Email, Guid? ContactId);

public sealed record CustomerPortalAccessRequest(Guid UserId, Guid? ContactId);

public sealed record CreateCustomerRequest(
    [param: Required, StringLength(200, MinimumLength = 1)] string Name,
    CustomerType Type,
    [param: EmailAddress, StringLength(320)] string? Email,
    [param: StringLength(50)] string? Phone,
    [param: StringLength(500)] string Address,
    [param: StringLength(500)] string? BillingAddress,
    [param: StringLength(100)] string? Industry,
    [param: StringLength(80)] string? PreferredLanguage,
    [param: StringLength(40)] string? PreferredCommunicationMethod,
    bool ConfirmPotentialDuplicate = false);

public sealed record UpdateCustomerRequest(
    [param: Required, StringLength(200, MinimumLength = 1)] string Name,
    CustomerType Type,
    [param: EmailAddress, StringLength(320)] string? Email,
    [param: StringLength(50)] string? Phone,
    [param: StringLength(500)] string Address,
    [param: StringLength(500)] string? BillingAddress,
    [param: StringLength(100)] string? Industry,
    [param: StringLength(80)] string? PreferredLanguage,
    [param: StringLength(40)] string? PreferredCommunicationMethod,
    bool ConfirmPotentialDuplicate = false);

public sealed record UpdateCustomerStatusRequest(CustomerStatus Status);
