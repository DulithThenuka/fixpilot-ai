namespace FixPilot.Domain;

public enum RequestStatus
{
    New,
    Triaged,
    Assigned,
    InProgress,
    OnHold,
    Completed,
    Cancelled,
    CompletionSubmitted,
    WaitingForCustomer,
    Reopened
}

public enum RequestPriority
{
    Low,
    Medium,
    High,
    Critical
}

public enum RequestSeverity
{
    Low,
    Moderate,
    High,
    Critical
}

public enum RequestSource
{
    CustomerPortal,
    Employee,
    Phone,
    Email,
    Integration
}

public sealed class ServiceRequest
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid OrganizationId { get; set; }
    public Organization? Organization { get; set; }
    public Guid CustomerId { get; set; }
    public Customer? Customer { get; set; }
    public Guid? CustomerSiteId { get; set; }
    public Guid? AssignedTechnicianId { get; set; }
    public Technician? AssignedTechnician { get; set; }
    public string Reference { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Category { get; set; } = "General";
    public string RequestType { get; set; } = "Incident";
    public string ClassificationMethod { get; set; } = "Rules";
    public RequestSource Source { get; set; } = RequestSource.Employee;
    public RequestSeverity Severity { get; set; } = RequestSeverity.Moderate;
    public Guid? DuplicateOfRequestId { get; set; }
    public string? ResolutionSummary { get; private set; }
    public RequestStatus Status { get; set; } = RequestStatus.New;
    public RequestPriority Priority { get; set; } = RequestPriority.Medium;
    public decimal? Latitude { get; set; }
    public decimal? Longitude { get; set; }
    public string? AiSummary { get; set; }
    public double? AiConfidence { get; set; }
    public DateTimeOffset? FirstRespondedAt { get; set; }
    public DateTimeOffset? ResponseDueAt { get; set; }
    public DateTimeOffset? ResolutionDueAt { get; set; }
    public DateTimeOffset? ResolvedAt { get; set; }
    public DateTimeOffset? SlaPausedAt { get; set; }
    public string? SlaPauseReason { get; set; }
    public int SlaPausedMinutes { get; set; }
    public int EscalationLevel { get; set; }
    public string? CancellationReason { get; set; }
    public DateTimeOffset CreatedAt { get; private set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public void AssignTo(Guid technicianId)
    {
        if (technicianId == Guid.Empty)
            throw new ArgumentException("A technician is required.", nameof(technicianId));
        if (Status is not (RequestStatus.New or RequestStatus.Triaged or
            RequestStatus.Assigned or RequestStatus.Reopened))
            throw new InvalidOperationException("Only triaged or assigned requests can be assigned.");

        AssignedTechnicianId = technicianId;
        FirstRespondedAt ??= DateTimeOffset.UtcNow;
        if (Status != RequestStatus.Assigned)
            TransitionTo(RequestStatus.Assigned);
        else
            UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void TransitionTo(RequestStatus status)
    {
        var allowed = (Status, status) switch
        {
            (RequestStatus.New, RequestStatus.Triaged or RequestStatus.Cancelled) => true,
            (RequestStatus.Triaged, RequestStatus.Assigned or RequestStatus.Cancelled) => true,
            (RequestStatus.Assigned, RequestStatus.InProgress or RequestStatus.Cancelled) => true,
            (RequestStatus.InProgress, RequestStatus.OnHold or RequestStatus.WaitingForCustomer or RequestStatus.CompletionSubmitted or RequestStatus.Cancelled) => true,
            (RequestStatus.OnHold, RequestStatus.InProgress or RequestStatus.Cancelled) => true,
            (RequestStatus.WaitingForCustomer, RequestStatus.InProgress or RequestStatus.Cancelled) => true,
            (RequestStatus.CompletionSubmitted, RequestStatus.InProgress or RequestStatus.Completed or RequestStatus.Cancelled) => true,
            (RequestStatus.Completed, RequestStatus.Reopened) => true,
            (RequestStatus.Reopened, RequestStatus.Triaged or RequestStatus.Assigned or RequestStatus.Cancelled) => true,
            _ => false
        };
        if (!allowed)
            throw new InvalidOperationException($"A request cannot move from {Status} to {status}.");

        Status = status;
        UpdatedAt = DateTimeOffset.UtcNow;
        if (status == RequestStatus.Completed)
            ResolvedAt = UpdatedAt;
        if (status == RequestStatus.Reopened)
        {
            ResolvedAt = null;
            ResolutionSummary = null;
            SlaPausedAt = null;
            SlaPauseReason = null;
            SlaPausedMinutes = 0;
            EscalationLevel = 0;
        }
    }

    public void PauseSla(string reason, DateTimeOffset now)
    {
        if (Status is RequestStatus.Completed or RequestStatus.Cancelled)
            throw new InvalidOperationException("A closed request cannot pause its SLA.");
        if (SlaPausedAt is not null)
            throw new InvalidOperationException("The SLA is already paused.");
        if (string.IsNullOrWhiteSpace(reason))
            throw new ArgumentException("A pause reason is required.", nameof(reason));

        SlaPausedAt = now;
        SlaPauseReason = reason.Trim();
    }

    public void ResumeSla(DateTimeOffset now, int? elapsedBusinessMinutes = null)
    {
        if (SlaPausedAt is null)
            throw new InvalidOperationException("The SLA is not paused.");

        var pausedMinutes = elapsedBusinessMinutes ??
            Math.Max(0, (int)(now - SlaPausedAt.Value).TotalMinutes);
        SlaPausedMinutes = checked(SlaPausedMinutes + pausedMinutes);
        if (ResponseDueAt is not null)
            ResponseDueAt = ResponseDueAt.Value.AddMinutes(pausedMinutes);
        if (ResolutionDueAt is not null)
            ResolutionDueAt = ResolutionDueAt.Value.AddMinutes(pausedMinutes);
        SlaPausedAt = null;
        SlaPauseReason = null;
    }

    public void SetCancellationReason(string reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
            throw new ArgumentException("A cancellation reason is required.", nameof(reason));
        CancellationReason = reason.Trim();
    }

    public void SetResolutionSummary(string summary)
    {
        if (string.IsNullOrWhiteSpace(summary))
            throw new ArgumentException("A customer-facing resolution summary is required.", nameof(summary));

        ResolutionSummary = summary.Trim();
    }
}
