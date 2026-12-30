using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using FixPilot.Domain;
using Microsoft.IdentityModel.Tokens;

namespace FixPilot.API.Services;

public sealed class JwtTokenService(IConfiguration configuration)
{
    public AuthResponse Create(
        User user,
        OrganizationMembership membership,
        Organization organization,
        IReadOnlyList<AuthWorkspace> workspaces,
        Guid sessionId,
        IReadOnlyList<string> permissions)
    {
        var expiresAt = DateTimeOffset.UtcNow.AddMinutes(
            int.Parse(configuration["Jwt:ExpiryMinutes"] ?? "15"));
        var claims = new List<Claim>
        {
            new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new Claim(JwtRegisteredClaimNames.Email, user.Email),
            new Claim(ClaimTypes.Name, user.Name),
            new Claim(ClaimTypes.Role, membership.Role.ToString()),
            new Claim("organization_id", organization.Id.ToString()),
            new Claim("membership_id", membership.Id.ToString()),
            new Claim("sid", sessionId.ToString())
        };
        if (membership.CustomRole is { IsActive: true } customRole)
            claims.Add(new Claim("custom_role", customRole.Name));
        claims.AddRange(permissions.Select(permission =>
            new Claim("permission", permission)));
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(
            configuration["Jwt:Key"] ?? throw new InvalidOperationException("Jwt:Key is required.")));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(
            issuer: configuration["Jwt:Issuer"],
            audience: configuration["Jwt:Audience"],
            claims: claims,
            expires: expiresAt.UtcDateTime,
            signingCredentials: credentials);

        return new AuthResponse(
            new JwtSecurityTokenHandler().WriteToken(token),
            new AuthUser(user.Id, user.Name, user.Email, membership.Role.ToString(),
                organization.Id, organization.Name, organization.Slug),
            workspaces, expiresAt);
    }
}

public sealed record AuthUser(
    Guid Id, string Name, string Email, string Role,
    Guid OrganizationId, string OrganizationName, string OrganizationSlug);

public sealed record AuthWorkspace(
    Guid OrganizationId, string OrganizationName, string OrganizationSlug, string Role);

public sealed record AuthResponse(
    string Token, AuthUser User, IReadOnlyList<AuthWorkspace> Workspaces,
    DateTimeOffset ExpiresAt);
