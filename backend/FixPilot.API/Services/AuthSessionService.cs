using System.Data;
using System.Security.Cryptography;
using System.Text;
using FixPilot.Domain;
using FixPilot.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

namespace FixPilot.API.Services;

public sealed class AuthSessionService(
    FixPilotDbContext db,
    JwtTokenService tokenService,
    IConfiguration configuration,
    IHostEnvironment environment)
{
    public async Task<AuthResponse> IssueAsync(
        User user,
        OrganizationMembership membership,
        Organization organization,
        HttpContext context,
        IReadOnlyList<AuthWorkspace> workspaces,
        CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.UtcNow;
        var expiresAt = now.AddDays(
            int.TryParse(configuration["Auth:RefreshTokenDays"], out var days)
                ? Math.Clamp(days, 1, 90)
                : 30);
        var session = new AuthSession
        {
            UserId = user.Id,
            OrganizationId = organization.Id,
            MembershipId = membership.Id,
            UserAgent = Truncate(context.Request.Headers.UserAgent.ToString(), 500),
            IpAddress = Truncate(context.Connection.RemoteIpAddress?.ToString() ?? "", 80),
            ExpiresAt = expiresAt
        };
        var rawRefreshToken = CreateRefreshToken(session.Id);
        db.AuthSessions.Add(session);
        db.AuthRefreshTokens.Add(new AuthRefreshToken
        {
            SessionId = session.Id,
            TokenHash = HashToken(rawRefreshToken),
            ExpiresAt = expiresAt
        });
        await db.SaveChangesAsync(cancellationToken);
        SetRefreshCookie(context, rawRefreshToken, expiresAt);

        var permissions = await GetPermissionsAsync(
            organization.Id, membership.Role, membership.CustomRoleId, cancellationToken);
        return tokenService.Create(
            user, membership, organization, workspaces, session.Id, permissions);
    }

    public async Task<AuthResponse?> RefreshAsync(
        string rawRefreshToken,
        HttpContext context,
        CancellationToken cancellationToken = default)
    {
        if (!TryGetSessionId(rawRefreshToken, out var sessionId))
            return null;

        await using var transaction = await db.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);
        var tokenHash = HashToken(rawRefreshToken);
        var storedToken = await db.AuthRefreshTokens.SingleOrDefaultAsync(
            item => item.SessionId == sessionId && item.TokenHash == tokenHash,
            cancellationToken);
        var session = await db.AuthSessions.SingleOrDefaultAsync(
            item => item.Id == sessionId, cancellationToken);
        if (storedToken is null || session is null ||
            session.RevokedAt is not null || session.ExpiresAt <= DateTimeOffset.UtcNow)
            return null;

        if (storedToken.UsedAt is not null || storedToken.RevokedAt is not null ||
            storedToken.ExpiresAt <= DateTimeOffset.UtcNow)
        {
            await RevokeSessionAsync(session, "refresh-token-reuse", cancellationToken);
            db.LoginSecurityEvents.Add(CreateEvent(
                session.UserId, session.OrganizationId, "", context,
                LoginSecurityEventType.RefreshTokenReuse,
                "A previously rotated refresh token was presented."));
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return null;
        }

        var now = DateTimeOffset.UtcNow;
        var tokenUsed = await db.AuthRefreshTokens
            .Where(item => item.Id == storedToken.Id &&
                item.UsedAt == null && item.RevokedAt == null &&
                item.ExpiresAt > now)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(item => item.UsedAt, now),
                cancellationToken);
        if (tokenUsed != 1)
        {
            await RevokeSessionAsync(session, "refresh-token-reuse", cancellationToken);
            db.LoginSecurityEvents.Add(CreateEvent(
                session.UserId, session.OrganizationId, "", context,
                LoginSecurityEventType.RefreshTokenReuse,
                "A refresh token was reused during rotation."));
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return null;
        }

        var user = await db.Users.SingleOrDefaultAsync(
            item => item.Id == session.UserId && item.IsActive,
            cancellationToken);
        var membership = await db.OrganizationMemberships
            .Include(item => item.Organization)
            .Include(item => item.CustomRole)
            .SingleOrDefaultAsync(item =>
                item.Id == session.MembershipId &&
                item.UserId == session.UserId &&
                item.OrganizationId == session.OrganizationId &&
                item.Status == MembershipStatus.Active &&
                (item.CustomRole == null || item.CustomRole.IsActive) &&
                item.Organization != null &&
                item.Organization.Status == OrganizationStatus.Active,
                cancellationToken);
        if (user is null || membership?.Organization is null)
        {
            await RevokeSessionAsync(session, "membership-inactive", cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return null;
        }

        var workspaces = await GetWorkspacesAsync(user.Id, cancellationToken);
        var permissions = await GetPermissionsAsync(
            membership.OrganizationId, membership.Role, membership.CustomRoleId,
            cancellationToken);
        var rotatedRefreshToken = CreateRefreshToken(session.Id);
        db.AuthRefreshTokens.Add(new AuthRefreshToken
        {
            SessionId = session.Id,
            TokenHash = HashToken(rotatedRefreshToken),
            ExpiresAt = session.ExpiresAt
        });
        session.LastSeenAt = now;
        session.UserAgent = Truncate(context.Request.Headers.UserAgent.ToString(), 500);
        session.IpAddress = Truncate(context.Connection.RemoteIpAddress?.ToString() ?? "", 80);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        SetRefreshCookie(context, rotatedRefreshToken, session.ExpiresAt);

        return tokenService.Create(
            user, membership, membership.Organization, workspaces,
            session.Id, permissions);
    }

    public Task<int> RevokeUserSessionsAsync(
        Guid userId,
        string reason,
        CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.UtcNow;
        return db.AuthSessions
            .Where(item => item.UserId == userId &&
                item.RevokedAt == null && item.ExpiresAt > now)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(item => item.RevokedAt, now)
                .SetProperty(item => item.RevokeReason, reason), cancellationToken);
    }

    public async Task RevokeSessionAsync(
        AuthSession session,
        string reason,
        CancellationToken cancellationToken = default)
    {
        session.RevokedAt = DateTimeOffset.UtcNow;
        session.RevokeReason = reason;
        await db.AuthRefreshTokens
            .Where(item => item.SessionId == session.Id && item.RevokedAt == null)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(
                    item => item.RevokedAt, DateTimeOffset.UtcNow),
                cancellationToken);
    }

    public async Task<IReadOnlyList<AuthWorkspace>> GetWorkspacesAsync(
        Guid userId,
        CancellationToken cancellationToken = default) =>
        await db.OrganizationMemberships.AsNoTracking()
            .Include(item => item.Organization)
            .Where(item => item.UserId == userId &&
                item.Status == MembershipStatus.Active &&
                item.Organization != null &&
                item.Organization.Status == OrganizationStatus.Active)
            .OrderBy(item => item.Organization!.Name)
            .Select(item => new AuthWorkspace(
                item.OrganizationId,
                item.Organization!.Name,
                item.Organization.Slug,
                item.Role.ToString()))
            .ToListAsync(cancellationToken);

    public static LoginSecurityEvent CreateEvent(
        Guid? userId,
        Guid? organizationId,
        string email,
        HttpContext context,
        LoginSecurityEventType type,
        string details) =>
        new()
        {
            UserId = userId,
            OrganizationId = organizationId,
            Email = Truncate(email.Trim().ToLowerInvariant(), 320),
            IpAddress = Truncate(context.Connection.RemoteIpAddress?.ToString() ?? "", 80),
            UserAgent = Truncate(context.Request.Headers.UserAgent.ToString(), 500),
            Type = type,
            Details = Truncate(details, 1000)
        };

    private async Task<IReadOnlyList<string>> GetPermissionsAsync(
        Guid organizationId,
        UserRole role,
        Guid? customRoleId,
        CancellationToken cancellationToken)
    {
        var grants = customRoleId is null
            ? PermissionCatalog.Defaults[role].ToHashSet(StringComparer.Ordinal)
            : new HashSet<string>(StringComparer.Ordinal);
        var permissionRole = customRoleId is Guid id
            ? $"custom:{id:N}"
            : role.ToString();
        var overrides = await db.OrganizationRolePermissions.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId &&
                item.Role == permissionRole)
            .ToListAsync(cancellationToken);
        foreach (var permission in overrides)
        {
            if (permission.IsGranted)
                grants.Add(permission.Permission);
            else
                grants.Remove(permission.Permission);
        }
        return grants.Order(StringComparer.Ordinal).ToArray();
    }

    private static string CreateRefreshToken(Guid sessionId) =>
        $"{sessionId:N}.{Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32))}";

    public void ClearRefreshCookie(HttpContext context) =>
        context.Response.Cookies.Delete("fixpilot_refresh", new CookieOptions
        {
            Path = "/api/auth",
            HttpOnly = true,
            Secure = context.Request.IsHttps || !environment.IsDevelopment(),
            SameSite = SameSiteMode.Lax
        });

    private void SetRefreshCookie(
        HttpContext context,
        string refreshToken,
        DateTimeOffset expiresAt) =>
        context.Response.Cookies.Append("fixpilot_refresh", refreshToken, new CookieOptions
        {
            HttpOnly = true,
            Secure = context.Request.IsHttps || !environment.IsDevelopment(),
            SameSite = SameSiteMode.Lax,
            Path = "/api/auth",
            Expires = expiresAt,
            IsEssential = true
        });

    private static bool TryGetSessionId(string token, out Guid sessionId)
    {
        sessionId = Guid.Empty;
        var separator = token.IndexOf('.');
        return separator == 32 &&
            Guid.TryParseExact(token[..separator], "N", out sessionId) &&
            token.Length > separator + 1;
    }

    private static string HashToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..maxLength];
}

public static class PermissionCatalog
{
    public static readonly string[] All =
    [
        "organization.read", "organization.manage", "members.manage",
        "security.manage", "customers.read", "customers.manage",
        "requests.read", "requests.manage", "requests.assign",
        "technicians.manage", "workorders.update", "portal.requests",
        "sla.manage", "analytics.read"
    ];

    public static readonly IReadOnlyDictionary<UserRole, HashSet<string>> Defaults =
        new Dictionary<UserRole, HashSet<string>>
        {
            [UserRole.Owner] = All.ToHashSet(StringComparer.Ordinal),
            [UserRole.Admin] = All.ToHashSet(StringComparer.Ordinal),
            [UserRole.Manager] =
            [
                "organization.read", "customers.read", "customers.manage",
                "requests.read", "requests.manage", "requests.assign",
                "technicians.manage", "sla.manage", "analytics.read"
            ],
            [UserRole.Technician] = ["organization.read", "requests.read", "workorders.update"],
            [UserRole.Customer] = ["portal.requests"]
        };
}
