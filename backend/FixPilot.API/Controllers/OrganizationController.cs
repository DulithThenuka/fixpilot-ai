using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text;
using FixPilot.API.Services;
using FixPilot.Infrastructure;
using FixPilot.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace FixPilot.API.Controllers;

[ApiController]
[Authorize]
[Route("api/organization")]
public sealed class OrganizationController(
    FixPilotDbContext db,
    IPasswordHasher<User> passwordHasher,
    AuthEmailDelivery emailDelivery,
    ILogger<OrganizationController> logger) : ControllerBase
{
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [HttpPost("register")]
    public async Task<ActionResult<OrganizationRegistrationResponse>> Register(
        OrganizationRegistrationRequest input)
    {
        if (!emailDelivery.IsAvailable)
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { message = "Email delivery is not configured." });
        if (input.Password.Length < 12 ||
            !input.Password.Any(char.IsUpper) ||
            !input.Password.Any(char.IsLower) ||
            !input.Password.Any(char.IsDigit) ||
            !input.Password.Any(character => !char.IsLetterOrDigit(character)))
            return BadRequest(new
            {
                message = "Use at least 12 characters with uppercase and lowercase letters, a number, and a symbol."
            });

        var ownerEmail = input.OwnerEmail.Trim().ToLowerInvariant();
        var slug = NormalizeSlug(string.IsNullOrWhiteSpace(input.Slug) ? input.Name : input.Slug);
        if (slug.Length is < 2 or > 100)
            return BadRequest(new { message = "Workspace slug must contain 2 to 100 letters or numbers." });
        if (!IsValidTimeZone(input.TimeZoneId))
            return BadRequest(new { message = "Select a valid time zone." });
        if (await db.Organizations.AnyAsync(item => item.Slug == slug))
            return Conflict(new { message = "That workspace URL is already in use." });
        if (await db.Users.AnyAsync(item => item.Email == ownerEmail))
            return Conflict(new { message = "An account with that email already exists. Sign in and create the workspace from your account instead." });

        await using var transaction = await db.Database.BeginTransactionAsync();
        try
        {
            var organization = new Organization(input.Name.Trim(), slug);
            organization.UpdateProfile(input.Name, input.BusinessType ?? "", input.ContactEmail ?? "",
                input.Phone ?? "", input.Address ?? "", input.TimeZoneId);
            var user = new User
            {
                OrganizationId = organization.Id,
                Organization = organization,
                Name = input.OwnerName.Trim(),
                Email = ownerEmail,
                PasswordHash = passwordHasher.HashPassword(new User(), input.Password),
                Role = UserRole.Owner
            };
            db.Organizations.Add(organization);
            db.Users.Add(user);
            await db.SaveChangesAsync();

            var membership = new OrganizationMembership(
                user.Id, organization.Id, UserRole.Owner);
            db.OrganizationMemberships.Add(membership);
            db.Branches.Add(new Branch(organization.Id, "Main Office", "HQ", "", ""));
            for (var day = 0; day < 7; day++)
            {
                var closed = day is 0 or 6;
                db.BusinessHours.Add(new BusinessHour(
                    organization.Id, day, "09:00", "17:00", closed));
            }

            var defaultCategories = new[] { "General", "Networking", "HVAC", "Infrastructure" };
            for (var index = 0; index < defaultCategories.Length; index++)
                db.ServiceCategories.Add(new ServiceCategory(
                    organization.Id, defaultCategories[index], "", index));

            var rawToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            db.AuthActionTokens.Add(new AuthActionToken
            {
                UserId = user.Id,
                OrganizationId = organization.Id,
                Purpose = AuthActionTokenPurpose.EmailVerification,
                TokenHash = Convert.ToHexString(SHA256.HashData(
                    Encoding.UTF8.GetBytes(rawToken))),
                ExpiresAt = DateTimeOffset.UtcNow.AddHours(24)
            });
            await db.SaveChangesAsync();
            var previewLink = await emailDelivery.SendActionLinkAsync(
                user.Email, "Verify your FixPilot email address",
                "/verify-email", rawToken, HttpContext.RequestAborted);
            await transaction.CommitAsync();

            return Accepted(new OrganizationRegistrationResponse(
                "Workspace created. Verify your email address before signing in.",
                previewLink));
        }
        catch (DbUpdateException exception)
        {
            await transaction.RollbackAsync();
            logger.LogWarning(exception, "Organization registration conflicted with a database constraint.");
            return Conflict(new { message = "The organization or owner account could not be created with those details." });
        }
    }

    [HttpGet("profile")]
    [Authorize(Policy = "permission:organization.read")]
    public async Task<ActionResult<OrganizationProfileDto>> GetProfile()
    {
        if (!TryGetOrganizationId(out var organizationId))
            return Unauthorized();

        var organization = await db.Organizations.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == organizationId);

        return organization is null ? NotFound() : Ok(ToProfileDto(organization));
    }

    [HttpPut("profile")]
    [Authorize(Roles = "Admin,Owner")]
    [Authorize(Policy = "permission:organization.manage")]
    public async Task<ActionResult<OrganizationProfileDto>> UpdateProfile(
        UpdateOrganizationProfileRequest input)
    {
        if (!TryGetOrganizationId(out var organizationId))
            return Unauthorized();

        if (string.IsNullOrWhiteSpace(input.Name))
            return BadRequest(new { message = "Organization name is required." });
        if (!IsValidTimeZone(input.TimeZoneId ?? "UTC"))
            return BadRequest(new { message = "Select a valid time zone." });

        var organization = await db.Organizations
            .SingleOrDefaultAsync(item => item.Id == organizationId);
        if (organization is null)
            return NotFound();

        organization.UpdateProfile(
            input.Name,
            input.BusinessType ?? organization.BusinessType,
            input.ContactEmail ?? organization.ContactEmail,
            input.Phone ?? organization.Phone,
            input.Address ?? organization.Address,
            input.TimeZoneId ?? organization.TimeZoneId);
        await db.SaveChangesAsync();

        return Ok(ToProfileDto(organization));
    }

    [HttpPut("lifecycle")]
    [Authorize(Roles = "Admin,Owner")]
    [Authorize(Policy = "permission:organization.manage")]
    public async Task<ActionResult<OrganizationProfileDto>> ChangeLifecycle(
        ChangeOrganizationLifecycleRequest input)
    {
        if (!TryGetOrganizationId(out var organizationId))
            return Unauthorized();
        if (!Enum.TryParse<OrganizationStatus>(input.Status, true, out var status) ||
            !Enum.IsDefined(status))
            return BadRequest(new { message = "Select a supported organization status." });

        var organization = await db.Organizations
            .SingleOrDefaultAsync(item => item.Id == organizationId);
        if (organization is null)
            return NotFound();

        try
        {
            organization.ChangeStatus(status);
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new { message = exception.Message });
        }

        await db.SaveChangesAsync();
        return Ok(ToProfileDto(organization));
    }

    [HttpGet("dashboard")]
    [Authorize(Policy = "permission:analytics.read")]
    public async Task<ActionResult<OrganizationDashboardDto>> GetDashboard()
    {
        if (!TryGetOrganizationId(out var organizationId))
            return Unauthorized();

        var totalRequests = await db.ServiceRequests.CountAsync(item => item.OrganizationId == organizationId);
        var openRequests = await db.ServiceRequests.CountAsync(item =>
            item.OrganizationId == organizationId &&
            item.Status != RequestStatus.Completed &&
            item.Status != RequestStatus.Cancelled);
        var activeMembers = await db.OrganizationMemberships.CountAsync(item =>
            item.OrganizationId == organizationId && item.Status == MembershipStatus.Active);
        var pendingInvitations = await db.OrganizationInvitations.CountAsync(item =>
            item.OrganizationId == organizationId &&
            item.Status == InvitationStatus.Pending &&
            item.ExpiresAt > DateTimeOffset.UtcNow);
        var activeBranches = await db.Branches.CountAsync(item =>
            item.OrganizationId == organizationId && item.IsActive);
        var activeCategories = await db.ServiceCategories.CountAsync(item =>
            item.OrganizationId == organizationId && item.IsActive);
        var upcomingHolidays = await db.OrganizationHolidays.CountAsync(item =>
            item.OrganizationId == organizationId &&
            item.Date >= DateOnly.FromDateTime(DateTime.UtcNow));

        return Ok(new OrganizationDashboardDto(totalRequests, openRequests, activeMembers,
            pendingInvitations, activeBranches, activeCategories, upcomingHolidays));
    }

    private bool TryGetOrganizationId(out Guid organizationId) =>
        Guid.TryParse(User.FindFirst("organization_id")?.Value, out organizationId);

    private static OrganizationProfileDto ToProfileDto(Organization organization) =>
        new(organization.Id, organization.Name, organization.Slug, organization.BusinessType,
            organization.ContactEmail, organization.Phone, organization.Address,
            organization.TimeZoneId, organization.Status.ToString(), organization.CreatedAt);

    private static bool IsValidTimeZone(string timeZoneId)
    {
        try
        {
            _ = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
            return true;
        }
        catch (TimeZoneNotFoundException)
        {
            return false;
        }
        catch (InvalidTimeZoneException)
        {
            return false;
        }
    }

    private static string NormalizeSlug(string value)
    {
        var builder = new StringBuilder();
        foreach (var character in value.Trim().ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(character))
                builder.Append(character);
            else if (builder.Length > 0 && builder[^1] != '-')
                builder.Append('-');
        }

        return builder.ToString().Trim('-');
    }
}

public sealed record OrganizationRegistrationResponse(
    string Message, string? PreviewLink);

public sealed record OrganizationRegistrationRequest(
    [param: Required, StringLength(200, MinimumLength = 2)] string Name,
    [param: StringLength(100)] string? Slug,
    [param: StringLength(120)] string? BusinessType,
    [param: EmailAddress, StringLength(320)] string? ContactEmail,
    [param: StringLength(50)] string? Phone,
    [param: StringLength(500)] string? Address,
    [param: Required, StringLength(100)] string TimeZoneId,
    [param: Required, StringLength(200, MinimumLength = 2)] string OwnerName,
    [param: Required, EmailAddress, StringLength(320)] string OwnerEmail,
    [param: Required, MinLength(12), StringLength(200)] string Password);

public sealed record UpdateOrganizationProfileRequest(
    [param: Required, StringLength(200, MinimumLength = 2)] string Name,
    [param: StringLength(120)] string? BusinessType,
    [param: EmailAddress, StringLength(320)] string? ContactEmail,
    [param: StringLength(50)] string? Phone,
    [param: StringLength(500)] string? Address,
    [param: StringLength(100)] string? TimeZoneId);

public sealed record ChangeOrganizationLifecycleRequest(
    [param: Required] string Status);

public sealed record OrganizationProfileDto(
    Guid Id, string Name, string Slug, string BusinessType, string ContactEmail,
    string Phone, string Address, string TimeZoneId, string Status, DateTimeOffset CreatedAt);

public sealed record OrganizationDashboardDto(
    int TotalRequests, int OpenRequests, int ActiveMembers, int PendingInvitations,
    int ActiveBranches, int ActiveCategories, int UpcomingHolidays);
