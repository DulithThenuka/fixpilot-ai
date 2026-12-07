namespace FixPilot.Domain;

public enum RequestStatus
{
    New,
    Triaged,
    Assigned,
    InProgress,
    OnHold,
    Completed,
    Cancelled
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
    public Guid? AssignedTechnicianId { get; set; }
    public Technician? AssignedTechnician { get; set; }
    public string Reference { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Category { get; set; } = "General";
    public RequestStatus Status { get; set; } = RequestStatus.New;
    public RequestPriority Priority { get; set; } = RequestPriority.Medium;
    public decimal? Latitude { get; set; }
    public decimal? Longitude { get; set; }
    public string? AiSummary { get; set; }
    public double? AiConfidence { get; set; }
    public DateTimeOffset CreatedAt { get; private set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}
