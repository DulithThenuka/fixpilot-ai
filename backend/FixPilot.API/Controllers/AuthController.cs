using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using FixPilot.Domain;
using FixPilot.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

namespace FixPilot.API.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class AuthController(
    FixPilotDbContext db,
    IConfiguration configuration) : ControllerBase
{
    [HttpPost("login")]
    public async Task<ActionResult<AuthResponse>> Login(LoginRequest request)
    {
        await EnsureDemoData();
        var hash = Hash(request.Password);
        var user = await db.Users.AsNoTracking()
            .Include(item => item.Organization)
            .FirstOrDefaultAsync(item => item.Email == request.Email && item.PasswordHash == hash);

        if (user is null)
            return Unauthorized(new { message = "Invalid email or password." });

        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new Claim(JwtRegisteredClaimNames.Email, user.Email),
            new Claim(ClaimTypes.Name, user.Name),
            new Claim(ClaimTypes.Role, user.Role.ToString()),
            new Claim("organization_id", user.OrganizationId.ToString())
        };
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(
            configuration["Jwt:Key"]!));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(
            issuer: configuration["Jwt:Issuer"],
            audience: configuration["Jwt:Audience"],
            claims: claims,
            expires: DateTime.UtcNow.AddMinutes(
                int.Parse(configuration["Jwt:ExpiryMinutes"] ?? "480")),
            signingCredentials: credentials);

        return Ok(new AuthResponse(
            new JwtSecurityTokenHandler().WriteToken(token),
            new AuthUser(user.Id, user.Name, user.Email, user.Role.ToString(),
                user.OrganizationId, user.Organization!.Name)));
    }

    private async Task EnsureDemoData()
    {
        await db.Database.EnsureCreatedAsync();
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
                PasswordHash = Hash("demo123"),
                Role = UserRole.Admin
            });

            var harbor = new Customer { OrganizationId = organization.Id, Name = "Harbor View Offices", Email = "facilities@harborview.com", Phone = "+1 555 0142", Address = "240 Harbor Avenue" };
            var metro = new Customer { OrganizationId = organization.Id, Name = "Metro Data Center", Email = "ops@metrodc.com", Phone = "+1 555 0188", Address = "18 Enterprise Way" };
            db.Customers.AddRange(harbor, metro);
            db.Users.Add(new User
            {
                OrganizationId = organization.Id,
                Name = harbor.Name,
                Email = harbor.Email,
                PasswordHash = Hash("demo123"),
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
                    PasswordHash = Hash("demo123"),
                    Role = UserRole.Customer
                });
            }
        }
        await db.SaveChangesAsync();
    }

    private static string Hash(string password) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(password)));
}

public sealed record LoginRequest(string Email, string Password);
public sealed record AuthUser(Guid Id, string Name, string Email, string Role,
    Guid OrganizationId, string OrganizationName);
public sealed record AuthResponse(string Token, AuthUser User);
