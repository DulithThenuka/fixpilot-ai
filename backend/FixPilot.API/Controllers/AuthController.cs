using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using FixPilot.API.Services;
using FixPilot.Domain;
using FixPilot.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FixPilot.API.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class AuthController(
    FixPilotDbContext db,
    IPasswordHasher<User> passwordHasher,
    JwtTokenService tokenService,
    ILogger<AuthController> logger) : ControllerBase
{
    [HttpPost("login")]
    public async Task<ActionResult<AuthResponse>> Login(LoginRequest request)
    {
        await EnsureDemoData();
        var email = request.Email.Trim().ToLowerInvariant();
        var user = await db.Users.FirstOrDefaultAsync(item => item.Email == email);
        if (user is null)
            return Unauthorized(new { message = "Invalid email or password." });

        var verification = passwordHasher.VerifyHashedPassword(
            user, user.PasswordHash, request.Password);
        var legacyHash = IsLegacyHashValid(user.PasswordHash, request.Password);
        if (verification == PasswordVerificationResult.Failed && !legacyHash)
            return Unauthorized(new { message = "Invalid email or password." });

        if (legacyHash || verification == PasswordVerificationResult.SuccessRehashNeeded)
        {
            user.PasswordHash = passwordHasher.HashPassword(user, request.Password);
            await db.SaveChangesAsync();
        }

        return await CreateSession(user, request.OrganizationId);
    }

    [Authorize]
    [HttpPost("switch-workspace")]
    public async Task<ActionResult<AuthResponse>> SwitchWorkspace(SwitchWorkspaceRequest request)
    {
        var userIdValue = User.FindFirst("sub")?.Value ??
            User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (!Guid.TryParse(userIdValue, out var userId))
            return Unauthorized();

        var user = await db.Users.SingleOrDefaultAsync(item => item.Id == userId);
        if (user is null)
            return Unauthorized();

        return await CreateSession(user, request.OrganizationId);
    }

    [AllowAnonymous]
    [HttpPost("accept-invitation")]
    public async Task<ActionResult<AuthResponse>> AcceptInvitation(AcceptInvitationRequest request)
    {
        var tokenHash = Convert.ToHexString(SHA256.HashData(
            Encoding.UTF8.GetBytes(request.Token)));
        var invitation = await db.OrganizationInvitations
            .Include(item => item.Organization)
            .Include(item => item.Branches)
            .SingleOrDefaultAsync(item => item.TokenHash == tokenHash);
        var now = DateTimeOffset.UtcNow;
        if (invitation is null || invitation.Status != InvitationStatus.Pending ||
            invitation.ExpiresAt <= now)
            return BadRequest(new { message = "This invitation is invalid, expired, or already used." });
        if (invitation.Organization?.Status != OrganizationStatus.Active)
            return Conflict(new { message = "This organization is not accepting invitations." });

        var user = await db.Users.SingleOrDefaultAsync(item => item.Email == invitation.Email);
        var createdUser = user is null;
        if (user is null)
        {
            user = new User
            {
                OrganizationId = invitation.OrganizationId,
                Name = request.Name.Trim(),
                Email = invitation.Email,
                PasswordHash = passwordHasher.HashPassword(new User(), request.Password),
                Role = invitation.Role
            };
            db.Users.Add(user);
        }
        else
        {
            var verification = passwordHasher.VerifyHashedPassword(
                user, user.PasswordHash, request.Password);
            var legacyHash = IsLegacyHashValid(user.PasswordHash, request.Password);
            if (verification == PasswordVerificationResult.Failed && !legacyHash)
                return Unauthorized(new { message = "Use the password for your existing account." });
            if (legacyHash || verification == PasswordVerificationResult.SuccessRehashNeeded)
                user.PasswordHash = passwordHasher.HashPassword(user, request.Password);
        }

        var membership = await db.OrganizationMemberships
            .Include(item => item.BranchAccess)
            .SingleOrDefaultAsync(item =>
                item.UserId == user.Id && item.OrganizationId == invitation.OrganizationId);
        if (membership is not null && membership.Status == MembershipStatus.Active)
            return Conflict(new { message = "This account is already a member of the organization." });

        var isAllBranches = invitation.Branches.Count == 0;
        if (membership is null)
        {
            membership = new OrganizationMembership(
                user.Id, invitation.OrganizationId, invitation.Role, isAllBranches);
            db.OrganizationMemberships.Add(membership);
        }
        else
        {
            if (membership.Role == UserRole.Owner)
                return Conflict(new { message = "An owner membership cannot be replaced by an invitation." });
            membership.Update(invitation.Role, MembershipStatus.Active, isAllBranches);
            db.BranchAccess.RemoveRange(membership.BranchAccess);
        }

        foreach (var branch in invitation.Branches)
            db.BranchAccess.Add(new BranchAccess(membership.Id, branch.BranchId));
        if (invitation.Role == UserRole.Technician &&
            !await db.Technicians.AnyAsync(item =>
                item.OrganizationId == invitation.OrganizationId &&
                item.Email.ToLower() == invitation.Email))
        {
            db.Technicians.Add(new Technician
            {
                OrganizationId = invitation.OrganizationId,
                Name = user.Name,
                Email = invitation.Email
            });
        }
        invitation.Accept(now);

        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException exception)
        {
            logger.LogWarning(exception, "Invitation acceptance conflicted with an existing membership.");
            return Conflict(new { message = "This invitation could not be accepted for this account." });
        }

        return await CreateSession(user, invitation.OrganizationId);
    }

    private async Task<ActionResult<AuthResponse>> CreateSession(User user, Guid? selectedOrganizationId)
    {
        var memberships = await db.OrganizationMemberships.AsNoTracking()
            .Include(item => item.Organization)
            .Where(item => item.UserId == user.Id &&
                item.Status == MembershipStatus.Active &&
                item.Organization != null &&
                item.Organization.Status == OrganizationStatus.Active)
            .OrderBy(item => item.Organization!.Name)
            .ToListAsync();

        var selected = selectedOrganizationId is null
            ? memberships.FirstOrDefault()
            : memberships.FirstOrDefault(item =>
                item.OrganizationId == selectedOrganizationId.Value);

        if (selected?.Organization is null)
            return Unauthorized(new { message = "No active membership exists for that workspace." });

        var workspaces = memberships.Select(item => new AuthWorkspace(
            item.OrganizationId,
            item.Organization!.Name,
            item.Organization.Slug,
            item.Role.ToString())).ToArray();

        return Ok(tokenService.Create(user, selected, selected.Organization, workspaces));
    }

    private async Task EnsureDemoData()
    {
        var organization = await db.Organizations.FirstOrDefaultAsync();
        if (organization is null)
        {
            organization = new Organization("Northstar Field Services", "northstar");
            db.Organizations.Add(organization);
            db.Users.Add(new User
            {
                OrganizationId = organization.Id,
                Name = "Alex Morgan",
                Email = "admin@fixpilot.ai",
                PasswordHash = HashLegacyPassword("demo123"),
                Role = UserRole.Admin
            });

            var harbor = new Customer { OrganizationId = organization.Id, Name = "Harbor View Offices", Email = "facilities@harborview.com", Phone = "+1 555 0142", Address = "240 Harbor Avenue" };
            var metro = new Customer { OrganizationId = organization.Id, Name = "Metro Data Center", Email = "ops@metrodc.com", Phone = "+1 555 0188", Address = "18 Enterprise Way" };
            harbor.Reference = CustomerApi.NewReference();
            metro.Reference = CustomerApi.NewReference();
            db.Customers.AddRange(harbor, metro);
            db.Users.Add(new User
            {
                OrganizationId = organization.Id,
                Name = harbor.Name,
                Email = harbor.Email,
                PasswordHash = HashLegacyPassword("demo123"),
                Role = UserRole.Customer
            });
            var maya = new Technician { OrganizationId = organization.Id, Name = "Maya Chen", Email = "maya@fixpilot.ai", Phone = "+1 555 0101", Skills = "Networking, Security cameras", IsAvailable = true };
            var jordan = new Technician { OrganizationId = organization.Id, Name = "Jordan Brooks", Email = "jordan@fixpilot.ai", Phone = "+1 555 0102", Skills = "HVAC, Electrical", IsAvailable = true };
            var sam = new Technician { OrganizationId = organization.Id, Name = "Sam Rivera", Email = "sam@fixpilot.ai", Phone = "+1 555 0103", Skills = "Servers, Data cabling", IsAvailable = false };
            db.Technicians.AddRange(maya, jordan, sam);
            db.ServiceRequests.AddRange(
                new ServiceRequest { OrganizationId = organization.Id, CustomerId = harbor.Id, AssignedTechnicianId = maya.Id, Reference = "SR-2601-1001", Title = "Office network outage", Description = "The third-floor network has stopped working for all staff.", Category = "Networking", Status = RequestStatus.Assigned, Priority = RequestPriority.High, AiSummary = "AI classified this as networking and estimated high priority.", AiConfidence = 0.92 },
                new ServiceRequest { OrganizationId = organization.Id, CustomerId = metro.Id, Reference = "SR-2601-1002", Title = "Server rack temperature alarm", Description = "Cooling alarms are active in the primary server rack.", Category = "Infrastructure", Status = RequestStatus.Triaged, Priority = RequestPriority.Critical, AiSummary = "AI classified this as infrastructure and estimated critical priority.", AiConfidence = 0.95 },
                new ServiceRequest { OrganizationId = organization.Id, CustomerId = harbor.Id, AssignedTechnicianId = jordan.Id, Reference = "SR-2601-1003", Title = "Conference room HVAC inspection", Description = "The conference room temperature is unstable.", Category = "HVAC", Status = RequestStatus.Completed, Priority = RequestPriority.Medium, AiSummary = "AI classified this as HVAC and estimated medium priority.", AiConfidence = 0.89 });
        }
        else
        {
            var customer = await db.Customers.FirstOrDefaultAsync(item =>
                item.OrganizationId == organization.Id && item.Email == "facilities@harborview.com");
            if (customer is not null && !await db.Users.AnyAsync(item =>
                item.OrganizationId == organization.Id && item.Email == customer.Email))
            {
                db.Users.Add(new User
                {
                    OrganizationId = organization.Id,
                    Name = customer.Name,
                    Email = customer.Email,
                    PasswordHash = HashLegacyPassword("demo123"),
                    Role = UserRole.Customer
                });
            }
        }

        await db.SaveChangesAsync();
        var organizationUsers = await db.Users
            .Where(item => item.OrganizationId == organization.Id)
            .ToListAsync();
        foreach (var member in organizationUsers)
        {
            if (!await db.OrganizationMemberships.AnyAsync(item =>
                item.UserId == member.Id && item.OrganizationId == organization.Id))
            {
                db.OrganizationMemberships.Add(new OrganizationMembership(
                    member.Id, organization.Id, member.Role));
            }
        }

        var demoCustomer = await db.Customers.FirstOrDefaultAsync(item =>
            item.OrganizationId == organization.Id &&
            item.Email == "facilities@harborview.com");
        var demoCustomerUser = await db.Users.FirstOrDefaultAsync(item =>
            item.OrganizationId == organization.Id &&
            item.Email == "facilities@harborview.com" &&
            item.Role == UserRole.Customer);
        if (demoCustomer is not null && demoCustomerUser is not null &&
            !await db.CustomerPortalMemberships.AnyAsync(item =>
                item.OrganizationId == organization.Id && item.UserId == demoCustomerUser.Id))
            db.CustomerPortalMemberships.Add(new CustomerPortalMembership
            {
                OrganizationId = organization.Id,
                CustomerId = demoCustomer.Id,
                UserId = demoCustomerUser.Id
            });

        if (!await db.Branches.AnyAsync(item => item.OrganizationId == organization.Id))
            db.Branches.Add(new Branch(organization.Id, "Main Office", "HQ", "", ""));

        if (!await db.BusinessHours.AnyAsync(item => item.OrganizationId == organization.Id))
        {
            for (var day = 0; day < 7; day++)
            {
                var closed = day is 0 or 6;
                db.BusinessHours.Add(new BusinessHour(
                    organization.Id, day, "09:00", "17:00", closed));
            }
        }

        if (!await db.ServiceCategories.AnyAsync(item => item.OrganizationId == organization.Id))
        {
            var categories = new[] { "General", "Networking", "HVAC", "Infrastructure" };
            for (var index = 0; index < categories.Length; index++)
                db.ServiceCategories.Add(new ServiceCategory(
                    organization.Id, categories[index], "", index));
        }

        await db.SaveChangesAsync();
    }

    private static bool IsLegacyHashValid(string storedHash, string password)
    {
        var legacyHash = HashLegacyPassword(password);
        return CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(storedHash),
            Encoding.ASCII.GetBytes(legacyHash));
    }

    private static string HashLegacyPassword(string password) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(password)));
}

public sealed record LoginRequest(
    [param: Required, EmailAddress] string Email,
    [param: Required] string Password,
    Guid? OrganizationId = null);

public sealed record SwitchWorkspaceRequest(Guid OrganizationId);

public sealed record AcceptInvitationRequest(
    [param: Required, StringLength(1000, MinimumLength = 20)] string Token,
    [param: Required, StringLength(200, MinimumLength = 2)] string Name,
    [param: Required, MinLength(12), StringLength(200)] string Password);
