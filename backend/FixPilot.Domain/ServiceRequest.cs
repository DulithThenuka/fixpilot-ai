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
    CompletionSubmitted
}

public enum RequestPriority
{
    Low,
    Medium,
    High,
    Critical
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
    public string? ResolutionSummary { get; private set; }
    public RequestStatus Status { get; set; } = RequestStatus.New;
    public RequestPriority Priority { get; set; } = RequestPriority.Medium;
    public decimal? Latitude { get; set; }
    public decimal? Longitude { get; set; }
    public string? AiSummary { get; set; }
    public double? AiConfidence { get; set; }
    public DateTimeOffset CreatedAt { get; private set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public void AssignTo(Guid technicianId)
    {
        if (technicianId == Guid.Empty)
            throw new ArgumentException("A technician is required.", nameof(technicianId));
        if (Status is not (RequestStatus.New or RequestStatus.Triaged or RequestStatus.Assigned))
            throw new InvalidOperationException("Only triaged or assigned requests can be assigned.");

        AssignedTechnicianId = technicianId;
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
            (RequestStatus.InProgress, RequestStatus.OnHold or RequestStatus.CompletionSubmitted or RequestStatus.Cancelled) => true,
            (RequestStatus.OnHold, RequestStatus.InProgress or RequestStatus.Cancelled) => true,
            (RequestStatus.CompletionSubmitted, RequestStatus.InProgress or RequestStatus.Completed or RequestStatus.Cancelled) => true,
            _ => false
        };
        if (!allowed)
            throw new InvalidOperationException($"A request cannot move from {Status} to {status}.");

        Status = status;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void SetResolutionSummary(string summary)
    {
        if (string.IsNullOrWhiteSpace(summary))
            throw new ArgumentException("A customer-facing resolution summary is required.", nameof(summary));

        ResolutionSummary = summary.Trim();
    }
}
