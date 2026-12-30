namespace FixPilot.Domain;

public enum RequestActivityType
{
    Submitted,
    Assigned,
    StatusChanged,
    WorkUpdate,
    CompletionSubmitted,
    Completed,
    PriorityChanged,
    SeverityChanged,
    DuplicateLinked,
    SlaPaused,
    SlaResumed,
    SlaBreached,
    Escalated,
    CommentAdded,
    AttachmentAdded,
    Reopened,
    Cancelled,
    AttachmentRemoved
}

public sealed class RequestActivity
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid OrganizationId { get; private set; }
    public Organization? Organization { get; private set; }
    public Guid ServiceRequestId { get; private set; }
    public ServiceRequest? ServiceRequest { get; private set; }
    public Guid? ActorUserId { get; private set; }
    public string ActorName { get; private set; } = string.Empty;
    public string ActorRole { get; private set; } = string.Empty;
    public RequestActivityType Type { get; private set; }
    public string Message { get; private set; } = string.Empty;
    public bool IsCustomerVisible { get; private set; }
    public int? MinutesWorked { get; private set; }
    public RequestStatus? FromStatus { get; private set; }
    public RequestStatus? ToStatus { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; } = DateTimeOffset.UtcNow;

    private RequestActivity()
    {
    }

    public RequestActivity(
        Guid organizationId,
        Guid serviceRequestId,
        Guid? actorUserId,
        string actorName,
        string actorRole,
        RequestActivityType type,
        string message,
        bool isCustomerVisible,
        int? minutesWorked = null,
        RequestStatus? fromStatus = null,
        RequestStatus? toStatus = null)
    {
        if (minutesWorked is < 0 or > 1440)
            throw new ArgumentOutOfRangeException(nameof(minutesWorked));

        OrganizationId = organizationId;
        ServiceRequestId = serviceRequestId;
        ActorUserId = actorUserId;
        ActorName = actorName.Trim();
        ActorRole = actorRole.Trim();
        Type = type;
        Message = message.Trim();
        IsCustomerVisible = isCustomerVisible;
        MinutesWorked = minutesWorked;
        FromStatus = fromStatus;
        ToStatus = toStatus;
    }
}
