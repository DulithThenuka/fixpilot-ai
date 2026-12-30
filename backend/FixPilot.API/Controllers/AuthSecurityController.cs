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
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace FixPilot.API.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class AuthSecurityController(
    FixPilotDbContext db,
    IPasswordHasher<User> passwordHasher,
    AuthSessionService sessionService,
    AuthEmailDelivery emailDelivery,
    MfaTotpService mfaService,
    IConfiguration configuration) : ControllerBase
{
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [HttpPost("refresh")]
    public async Task<ActionResult<AuthResponse>> Refresh()
    {
        var expectedOrigin = configuration["Frontend:Origin"];
        var origin = Request.Headers.Origin.ToString();
        if (string.IsNullOrWhiteSpace(expectedOrigin) ||
            !string.Equals(
                origin.TrimEnd('/'),
                expectedOrigin.TrimEnd('/'),
                StringComparison.OrdinalIgnoreCase))
            return Forbid();

        var rawRefreshToken = Request.Cookies["fixpilot_refresh"];
        if (string.IsNullOrWhiteSpace(rawRefreshToken))
            return Unauthorized(new { message = "A refresh session is required." });

        var response = await sessionService.RefreshAsync(
            rawRefreshToken, HttpContext, HttpContext.RequestAborted);
        if (response is null)
        {
            sessionService.ClearRefreshCookie(HttpContext);
            return Unauthorized(new { message = "This refresh session is invalid or expired." });
        }
        return Ok(response);
    }

    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [HttpPost("email/verify")]
    public async Task<IActionResult> VerifyEmail(VerifyEmailRequest input)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        var token = await ConsumeActionToken(
            input.Token, AuthActionTokenPurpose.EmailVerification);
        if (token is null)
            return BadRequest(new { message = "This verification link is invalid or expired." });

        var user = await db.Users.SingleOrDefaultAsync(item => item.Id == token.UserId);
        if (user is null)
            return BadRequest(new { message = "This verification link is invalid or expired." });

        user.EmailVerifiedAt ??= DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return Ok(new { message = "Email address verified. You can now sign in." });
    }

    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [HttpPost("email/resend-verification")]
    public async Task<IActionResult> ResendVerification(EmailRequest input)
    {
        if (!emailDelivery.IsAvailable)
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { message = "Email delivery is not configured." });

        var email = input.Email.Trim().ToLowerInvariant();
        var user = await db.Users.SingleOrDefaultAsync(item =>
            item.Email == email && item.IsActive && item.EmailVerifiedAt == null);
        if (user is null)
            return Ok(new { message = "If the account needs verification, a link will be sent." });

        var result = await SendActionToken(
            user, null, AuthActionTokenPurpose.EmailVerification,
            TimeSpan.FromHours(24), "/verify-email", "Verify your FixPilot email address");
        return Ok(new
        {
            message = "If the account needs verification, a link will be sent.",
            previewLink = result
        });
    }

    [Authorize]
    [HttpGet("mfa/status")]
    public async Task<IActionResult> GetMfaStatus()
    {
        var user = await GetCurrentUser();
        return user is null
            ? Unauthorized()
            : Ok(new { enabled = user.IsMfaEnabled });
    }

    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [HttpPost("password/forgot")]
    public async Task<IActionResult> RequestPasswordReset(EmailRequest input)
    {
        if (!emailDelivery.IsAvailable)
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { message = "Email delivery is not configured." });

        var email = input.Email.Trim().ToLowerInvariant();
        var user = await db.Users.SingleOrDefaultAsync(item =>
            item.Email == email && item.IsActive);
        if (user is null)
            return Ok(new { message = "If the account exists, a reset link will be sent." });

        var previewLink = await SendActionToken(
            user, null, AuthActionTokenPurpose.PasswordReset,
            TimeSpan.FromHours(1), "/reset-password", "Reset your FixPilot password");
        return Ok(new
        {
            message = "If the account exists, a reset link will be sent.",
            previewLink
        });
    }

    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [HttpPost("password/reset")]
    public async Task<IActionResult> ResetPassword(ResetPasswordRequest input)
    {
        if (!IsStrongPassword(input.NewPassword))
            return BadRequest(new { message = PasswordPolicyMessage });

        await using var transaction = await db.Database.BeginTransactionAsync();
        var token = await ConsumeActionToken(input.Token, AuthActionTokenPurpose.PasswordReset);
        if (token is null)
            return BadRequest(new { message = "This reset link is invalid or expired." });

        var user = await db.Users.SingleOrDefaultAsync(item => item.Id == token.UserId);
        if (user is null || !user.IsActive)
            return BadRequest(new { message = "This reset link is invalid or expired." });

        user.PasswordHash = passwordHasher.HashPassword(user, input.NewPassword);
        user.FailedLoginAttempts = 0;
        user.LockoutEndsAt = null;
        await sessionService.RevokeUserSessionsAsync(user.Id, "password-reset");
        db.LoginSecurityEvents.Add(AuthSessionService.CreateEvent(
            user.Id, user.OrganizationId, user.Email, HttpContext,
            LoginSecurityEventType.PasswordReset, "Password was reset."));
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        sessionService.ClearRefreshCookie(HttpContext);
        return Ok(new { message = "Password reset. Sign in with your new password." });
    }

    [Authorize]
    [HttpPost("password/change")]
    public async Task<IActionResult> ChangePassword(ChangePasswordRequest input)
    {
        var user = await GetCurrentUser();
        if (user is null)
            return Unauthorized();
        if (passwordHasher.VerifyHashedPassword(user, user.PasswordHash, input.CurrentPassword) ==
                PasswordVerificationResult.Failed &&
            !IsLegacyHashValid(user.PasswordHash, input.CurrentPassword))
            return BadRequest(new { message = "The current password is incorrect." });
        if (!IsStrongPassword(input.NewPassword))
            return BadRequest(new { message = PasswordPolicyMessage });

        user.PasswordHash = passwordHasher.HashPassword(user, input.NewPassword);
        user.FailedLoginAttempts = 0;
        user.LockoutEndsAt = null;
        var sessionId = GetSessionId();
        if (sessionId is not null)
        {
            var current = await db.AuthSessions.SingleOrDefaultAsync(item =>
                item.Id == sessionId && item.UserId == user.Id);
            if (current is not null)
                await sessionService.RevokeSessionAsync(current, "password-changed");
        }
        await sessionService.RevokeUserSessionsAsync(user.Id, "password-changed");
        db.LoginSecurityEvents.Add(AuthSessionService.CreateEvent(
            user.Id, user.OrganizationId, user.Email, HttpContext,
            LoginSecurityEventType.PasswordChanged, "Password was changed."));
        await db.SaveChangesAsync();
        sessionService.ClearRefreshCookie(HttpContext);
        return Ok(new { message = "Password changed. Sign in again on your devices." });
    }

    [Authorize]
    [HttpPost("mfa/setup")]
    public async Task<IActionResult> SetupMfa()
    {
        var user = await GetCurrentUser();
        if (user is null)
            return Unauthorized();
        var secret = mfaService.GenerateSecret();
        user.PendingMfaSecretProtected = mfaService.Protect(secret);
        await db.SaveChangesAsync();
        return Ok(new
        {
            secret,
            otpauthUri = MfaTotpService.CreateOtpAuthUri(user.Email, secret),
            message = "Add this secret to an authenticator app, then confirm with its current code."
        });
    }

    [Authorize]
    [HttpPost("mfa/enable")]
    public async Task<IActionResult> EnableMfa(MfaCodeRequest input)
    {
        var user = await GetCurrentUser();
        if (user is null)
            return Unauthorized();
        if (user.PendingMfaSecretProtected is null ||
            !mfaService.Verify(user.PendingMfaSecretProtected, input.Code, DateTimeOffset.UtcNow))
            return BadRequest(new { message = "The authenticator code is invalid or setup has expired." });

        user.MfaSecretProtected = user.PendingMfaSecretProtected;
        user.PendingMfaSecretProtected = null;
        user.IsMfaEnabled = true;
        db.LoginSecurityEvents.Add(AuthSessionService.CreateEvent(
            user.Id, GetOrganizationId(), user.Email, HttpContext,
            LoginSecurityEventType.MfaEnabled, "Multi-factor authentication enabled."));
        await db.SaveChangesAsync();
        return Ok(new { enabled = true });
    }

    [Authorize]
    [HttpPost("mfa/disable")]
    public async Task<IActionResult> DisableMfa(DisableMfaRequest input)
    {
        var user = await GetCurrentUser();
        if (user is null)
            return Unauthorized();
        if (!user.IsMfaEnabled || user.MfaSecretProtected is null ||
            (passwordHasher.VerifyHashedPassword(user, user.PasswordHash, input.Password) ==
                PasswordVerificationResult.Failed &&
                !IsLegacyHashValid(user.PasswordHash, input.Password)) ||
            !mfaService.Verify(user.MfaSecretProtected, input.Code, DateTimeOffset.UtcNow))
            return BadRequest(new { message = "The password or authenticator code is incorrect." });

        user.IsMfaEnabled = false;
        user.MfaSecretProtected = null;
        user.PendingMfaSecretProtected = null;
        db.LoginSecurityEvents.Add(AuthSessionService.CreateEvent(
            user.Id, GetOrganizationId(), user.Email, HttpContext,
            LoginSecurityEventType.MfaDisabled, "Multi-factor authentication disabled."));
        await db.SaveChangesAsync();
        return Ok(new { enabled = false });
    }

    [Authorize]
    [HttpGet("sessions")]
    public async Task<ActionResult<IEnumerable<AuthSessionDto>>> GetSessions()
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();
        var currentSessionId = GetSessionId();
        var now = DateTimeOffset.UtcNow;
        var sessions = await db.AuthSessions.AsNoTracking()
            .Where(item => item.UserId == userId &&
                item.RevokedAt == null && item.ExpiresAt > now)
            .OrderByDescending(item => item.LastSeenAt)
            .Select(item => new AuthSessionDto(
                item.Id, item.UserAgent, item.IpAddress, item.CreatedAt,
                item.LastSeenAt, item.ExpiresAt, item.Id == currentSessionId))
            .ToListAsync();
        return Ok(sessions);
    }

    [Authorize]
    [HttpDelete("sessions/{id:guid}")]
    public async Task<IActionResult> RevokeSession(Guid id)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();
        var session = await db.AuthSessions.SingleOrDefaultAsync(item =>
            item.Id == id && item.UserId == userId && item.RevokedAt == null);
        if (session is null)
            return NotFound();
        await sessionService.RevokeSessionAsync(session, "user-revoked");
        if (session.Id == GetSessionId())
            sessionService.ClearRefreshCookie(HttpContext);
        db.LoginSecurityEvents.Add(AuthSessionService.CreateEvent(
            userId, session.OrganizationId, "", HttpContext,
            LoginSecurityEventType.SessionRevoked, "An active session was revoked."));
        await db.SaveChangesAsync();
        return NoContent();
    }

    [Authorize]
    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        if (!TryGetUserId(out var userId) || GetSessionId() is not { } sessionId)
            return Unauthorized();
        var session = await db.AuthSessions.SingleOrDefaultAsync(item =>
            item.Id == sessionId && item.UserId == userId && item.RevokedAt == null);
        if (session is null)
        {
            sessionService.ClearRefreshCookie(HttpContext);
            return NoContent();
        }
        await sessionService.RevokeSessionAsync(session, "logout");
        db.LoginSecurityEvents.Add(AuthSessionService.CreateEvent(
            userId, session.OrganizationId, "", HttpContext,
            LoginSecurityEventType.SessionRevoked, "User signed out."));
        await db.SaveChangesAsync();
        sessionService.ClearRefreshCookie(HttpContext);
        return NoContent();
    }

    [Authorize(Policy = "permission:security.manage")]
    [HttpGet("security-events")]
    public async Task<ActionResult<IEnumerable<LoginSecurityEventDto>>> GetSecurityEvents(
        [FromQuery] int limit = 100)
    {
        var organizationId = GetOrganizationId();
        var events = await db.LoginSecurityEvents.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId)
            .OrderByDescending(item => item.CreatedAt)
            .Take(Math.Clamp(limit, 1, 200))
            .Select(item => new LoginSecurityEventDto(
                item.Id, item.Email, item.IpAddress, item.UserAgent,
                item.Type.ToString(), item.Details, item.CreatedAt))
            .ToListAsync();
        return Ok(events);
    }

    private async Task<string?> SendActionToken(
        User user,
        Guid? organizationId,
        AuthActionTokenPurpose purpose,
        TimeSpan lifetime,
        string path,
        string subject)
    {
        var rawToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        db.AuthActionTokens.Add(new AuthActionToken
        {
            UserId = user.Id,
            OrganizationId = organizationId,
            Purpose = purpose,
            TokenHash = HashToken(rawToken),
            ExpiresAt = DateTimeOffset.UtcNow.Add(lifetime)
        });
        await db.SaveChangesAsync();
        return await emailDelivery.SendActionLinkAsync(
            user.Email, subject, path, rawToken, HttpContext.RequestAborted);
    }

    private async Task<AuthActionToken?> ConsumeActionToken(
        string rawToken,
        AuthActionTokenPurpose purpose)
    {
        if (rawToken.Length is < 40 or > 100)
            return null;
        var tokenHash = HashToken(rawToken);
        var now = DateTimeOffset.UtcNow;
        var consumed = await db.AuthActionTokens
            .Where(item => item.TokenHash == tokenHash &&
                item.Purpose == purpose &&
                item.UsedAt == null &&
                item.ExpiresAt > now)
            .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.UsedAt, now));
        if (consumed != 1)
            return null;
        return await db.AuthActionTokens.SingleOrDefaultAsync(item =>
            item.TokenHash == tokenHash && item.Purpose == purpose);
    }

    private async Task<User?> GetCurrentUser()
    {
        if (!TryGetUserId(out var userId))
            return null;
        return await db.Users.SingleOrDefaultAsync(item => item.Id == userId && item.IsActive);
    }

    private bool TryGetUserId(out Guid userId) =>
        Guid.TryParse(User.FindFirstValue("sub") ??
            User.FindFirstValue(ClaimTypes.NameIdentifier), out userId);

    private Guid? GetSessionId() =>
        Guid.TryParse(User.FindFirstValue("sid"), out var sessionId) ? sessionId : null;

    private Guid GetOrganizationId() =>
        Guid.TryParse(User.FindFirstValue("organization_id"), out var organizationId)
            ? organizationId
            : throw new InvalidOperationException("Organization claim is missing.");

    private static string HashToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private static bool IsLegacyHashValid(string storedHash, string password)
    {
        var legacyHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(password)));
        return CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(storedHash), Encoding.ASCII.GetBytes(legacyHash));
    }

    private const string PasswordPolicyMessage =
        "Use at least 12 characters with uppercase and lowercase letters, a number, and a symbol.";

    private static bool IsStrongPassword(string password) =>
        password.Length >= 12 &&
        password.Any(char.IsUpper) &&
        password.Any(char.IsLower) &&
        password.Any(char.IsDigit) &&
        password.Any(character => !char.IsLetterOrDigit(character));
}

public sealed record EmailRequest(
    [param: Required, EmailAddress, StringLength(320)] string Email);

public sealed record VerifyEmailRequest(
    [param: Required, StringLength(100)] string Token);

public sealed record ResetPasswordRequest(
    [param: Required, StringLength(100)] string Token,
    [param: Required, StringLength(200, MinimumLength = 12)] string NewPassword);

public sealed record ChangePasswordRequest(
    [param: Required] string CurrentPassword,
    [param: Required, StringLength(200, MinimumLength = 12)] string NewPassword);

public sealed record MfaCodeRequest(
    [param: Required, RegularExpression("^[0-9]{6}$")] string Code);

public sealed record DisableMfaRequest(
    [param: Required] string Password,
    [param: Required, RegularExpression("^[0-9]{6}$")] string Code);

public sealed record AuthSessionDto(
    Guid Id, string UserAgent, string IpAddress, DateTimeOffset CreatedAt,
    DateTimeOffset LastSeenAt, DateTimeOffset ExpiresAt, bool IsCurrent);

public sealed record LoginSecurityEventDto(
    Guid Id, string Email, string IpAddress, string UserAgent,
    string Type, string Details, DateTimeOffset CreatedAt);
