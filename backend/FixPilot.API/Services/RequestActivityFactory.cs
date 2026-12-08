using System.Security.Claims;
using FixPilot.Domain;

namespace FixPilot.API.Services;

public static class RequestActivityFactory
{
    public static RequestActivity Create(
        ClaimsPrincipal actor,
        Guid organizationId,
        Guid serviceRequestId,
        RequestActivityType type,
        string message,
        bool isCustomerVisible,
        int? minutesWorked = null,
        RequestStatus? fromStatus = null,
        RequestStatus? toStatus = null)
    {
        TenantClaims.TryGetUserId(actor, out var actorUserId);
        var actorName = actor.Identity?.Name ??
            actor.FindFirst(ClaimTypes.Email)?.Value ??
            actor.FindFirst("email")?.Value ??
            "Unknown user";
        var actorRole = actor.FindFirst(ClaimTypes.Role)?.Value ?? "Unknown";

        return new RequestActivity(
            organizationId,
            serviceRequestId,
            actorUserId == Guid.Empty ? null : actorUserId,
            actorName,
            actorRole,
            type,
            message,
            isCustomerVisible,
            minutesWorked,
            fromStatus,
            toStatus);
    }

    public static RequestActivityDto ToDto(RequestActivity activity) => new(
        activity.Id,
        activity.Type.ToString(),
        activity.ActorName,
        activity.ActorRole,
        activity.Message,
        activity.IsCustomerVisible,
        activity.MinutesWorked,
        activity.FromStatus?.ToString(),
        activity.ToStatus?.ToString(),
        activity.CreatedAt);
}

public sealed record RequestActivityDto(
    Guid Id,
    string Type,
    string ActorName,
    string ActorRole,
    string Message,
    bool IsCustomerVisible,
    int? MinutesWorked,
    string? FromStatus,
    string? ToStatus,
    DateTimeOffset CreatedAt);
