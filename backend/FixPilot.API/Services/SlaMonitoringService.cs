using System.Data.Common;
using System.Security.Claims;
using FixPilot.Domain;
using FixPilot.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace FixPilot.API.Services;

public sealed class SlaMonitoringService(
    IServiceScopeFactory scopeFactory,
    ILogger<SlaMonitoringService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
            await using var scope = scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<FixPilotDbContext>();
            try
            {
                await ProcessOverdueRequests(db, stoppingToken);
            }
            catch (DbException exception)
            {
                logger.LogError(exception, "SLA monitoring could not reach the database.");
            }
        }
    }

    public static async Task ProcessOverdueRequests(
        FixPilotDbContext db,
        CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.UtcNow;
        var requests = await db.ServiceRequests
            .Where(item => item.Status != RequestStatus.Completed &&
                item.Status != RequestStatus.Cancelled &&
                item.SlaPausedAt == null)
            .ToListAsync(cancellationToken);
        foreach (var request in requests)
        {
            if (request.FirstRespondedAt is null &&
                request.ResponseDueAt is { } responseDue && responseDue <= now &&
                !await db.ServiceRequestSlaEvents.AnyAsync(item =>
                    item.ServiceRequestId == request.Id && item.Type == "ResponseBreach",
                    cancellationToken))
            {
                AddEvent(db, request, "ResponseBreach",
                    "The first-response target has been exceeded.", 0);
                AddActivity(db, request, RequestActivityType.SlaBreached,
                    "First-response SLA breached.");
            }

            if (request.ResolutionDueAt is not { } resolutionDue ||
                resolutionDue > now)
                continue;

            if (!await db.ServiceRequestSlaEvents.AnyAsync(item =>
                    item.ServiceRequestId == request.Id && item.Type == "ResolutionBreach",
                    cancellationToken))
            {
                AddEvent(db, request, "ResolutionBreach",
                    "The resolution target has been exceeded.", 0);
                AddActivity(db, request, RequestActivityType.SlaBreached,
                    "Resolution SLA breached.");
            }

            var policy = await db.ServiceRequestSlaPolicies.SingleOrDefaultAsync(item =>
                item.OrganizationId == request.OrganizationId &&
                item.Priority == request.Priority, cancellationToken);
            if (policy is null || policy.EscalateAfterMinutes <= 0)
                continue;
            var overdueMinutes = (now - resolutionDue).TotalMinutes;
            var targetLevel = Math.Min(5,
                (int)(overdueMinutes / policy.EscalateAfterMinutes));
            if (targetLevel <= request.EscalationLevel)
                continue;

            request.EscalationLevel = targetLevel;
            request.UpdatedAt = now;
            AddEvent(db, request, "Escalated",
                $"Automatically escalated to level {targetLevel}.", targetLevel);
            AddActivity(db, request, RequestActivityType.Escalated,
                $"SLA escalation level {targetLevel} triggered.");
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private static void AddEvent(
        FixPilotDbContext db,
        ServiceRequest request,
        string type,
        string details,
        int escalationLevel) =>
        db.ServiceRequestSlaEvents.Add(new ServiceRequestSlaEvent
        {
            OrganizationId = request.OrganizationId,
            ServiceRequestId = request.Id,
            Type = type,
            Details = details,
            EscalationLevel = escalationLevel
        });

    private static void AddActivity(
        FixPilotDbContext db,
        ServiceRequest request,
        RequestActivityType type,
        string message) =>
        db.RequestActivities.Add(new RequestActivity(
            request.OrganizationId,
            request.Id,
            null,
            "SLA Monitor",
            "System",
            type,
            message,
            false));
}
