namespace FixPilot.Domain;

public sealed class CustomerContact
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid OrganizationId { get; set; }
    public Guid CustomerId { get; set; }
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string? JobTitle { get; set; }
    public string? Department { get; set; }
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string? AlternativePhone { get; set; }
    public string Role { get; set; } = "General Contact";
    public string PreferredCommunicationMethod { get; set; } = "Email";
    public bool IsPrimary { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; private set; } = DateTimeOffset.UtcNow;
}

public sealed class CustomerSite
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid OrganizationId { get; set; }
    public Guid CustomerId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Code { get; set; }
    public string Address { get; set; } = string.Empty;
    public string City { get; set; } = string.Empty;
    public string Country { get; set; } = string.Empty;
    public string? ContactPerson { get; set; }
    public string? ContactNumber { get; set; }
    public decimal? Latitude { get; set; }
    public decimal? Longitude { get; set; }
    public string? OperatingHours { get; set; }
    public string? AccessInstructions { get; set; }
    public string? SpecialRequirements { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; private set; } = DateTimeOffset.UtcNow;
}

public enum CustomerNoteVisibility
{
    Internal,
    CustomerVisible
}

public sealed class CustomerNote
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid OrganizationId { get; set; }
    public Guid CustomerId { get; set; }
    public Guid? ContactId { get; set; }
    public Guid? SiteId { get; set; }
    public Guid? CreatedByUserId { get; set; }
    public string Body { get; set; } = string.Empty;
    public CustomerNoteVisibility Visibility { get; set; } = CustomerNoteVisibility.Internal;
    public DateTimeOffset CreatedAt { get; private set; } = DateTimeOffset.UtcNow;
}

public sealed class CustomerInteraction
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid OrganizationId { get; set; }
    public Guid CustomerId { get; set; }
    public Guid? ContactId { get; set; }
    public Guid? ServiceRequestId { get; set; }
    public Guid? CreatedByUserId { get; set; }
    public string Channel { get; set; } = "Phone Call";
    public string Subject { get; set; } = string.Empty;
    public string Summary { get; set; } = string.Empty;
    public string? Outcome { get; set; }
    public DateTimeOffset OccurredAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? FollowUpAt { get; set; }
    public DateTimeOffset CreatedAt { get; private set; } = DateTimeOffset.UtcNow;
}

public enum CustomerComplaintPriority
{
    Low,
    Medium,
    High
}

public enum CustomerComplaintStatus
{
    Submitted,
    Open,
    Assigned,
    UnderInvestigation,
    Resolved,
    Closed,
    Reopened
}

public sealed class CustomerComplaint
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid OrganizationId { get; set; }
    public Guid CustomerId { get; set; }
    public Guid? ServiceRequestId { get; set; }
    public Guid? AssignedUserId { get; set; }
    public string Reference { get; set; } = string.Empty;
    public string Category { get; set; } = "Other";
    public string Description { get; set; } = string.Empty;
    public CustomerComplaintPriority Priority { get; set; } = CustomerComplaintPriority.Medium;
    public CustomerComplaintStatus Status { get; private set; } = CustomerComplaintStatus.Submitted;
    public string? Resolution { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; private set; } = DateTimeOffset.UtcNow;

    public void ChangeStatus(CustomerComplaintStatus status, string? resolution)
    {
        var allowed = (Status, status) switch
        {
            (CustomerComplaintStatus.Submitted, CustomerComplaintStatus.Open or CustomerComplaintStatus.Assigned) => true,
            (CustomerComplaintStatus.Open, CustomerComplaintStatus.Assigned or CustomerComplaintStatus.UnderInvestigation) => true,
            (CustomerComplaintStatus.Assigned, CustomerComplaintStatus.UnderInvestigation or CustomerComplaintStatus.Open) => true,
            (CustomerComplaintStatus.UnderInvestigation, CustomerComplaintStatus.Resolved or CustomerComplaintStatus.Assigned) => true,
            (CustomerComplaintStatus.Resolved, CustomerComplaintStatus.Closed or CustomerComplaintStatus.Reopened) => true,
            (CustomerComplaintStatus.Closed, CustomerComplaintStatus.Reopened) => true,
            (CustomerComplaintStatus.Reopened, CustomerComplaintStatus.Open or CustomerComplaintStatus.Assigned) => true,
            _ => false
        };
        if (!allowed)
            throw new InvalidOperationException($"A complaint cannot move from {Status} to {status}.");
        if (status == CustomerComplaintStatus.Resolved && string.IsNullOrWhiteSpace(resolution))
            throw new ArgumentException("A resolution is required before a complaint can be resolved.", nameof(resolution));

        Status = status;
        if (status == CustomerComplaintStatus.Resolved)
            Resolution = resolution!.Trim();
        UpdatedAt = DateTimeOffset.UtcNow;
    }
}

public sealed class CustomerComplaintHistory
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid OrganizationId { get; set; }
    public Guid ComplaintId { get; set; }
    public Guid? ActorUserId { get; set; }
    public CustomerComplaintStatus FromStatus { get; set; }
    public CustomerComplaintStatus ToStatus { get; set; }
    public string Note { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; private set; } = DateTimeOffset.UtcNow;
}

public sealed class CustomerFeedback
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid OrganizationId { get; set; }
    public Guid CustomerId { get; set; }
    public Guid ServiceRequestId { get; set; }
    public Guid? ContactId { get; set; }
    public Guid? CreatedByUserId { get; set; }
    public int Rating { get; set; }
    public int? NetPromoterScore { get; set; }
    public string? Comment { get; set; }
    public DateTimeOffset CreatedAt { get; private set; } = DateTimeOffset.UtcNow;
}

public sealed class CustomerTag
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid OrganizationId { get; set; }
    public string Name { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; private set; } = DateTimeOffset.UtcNow;
}

public sealed class CustomerTagAssignment
{
    public Guid OrganizationId { get; set; }
    public Guid CustomerId { get; set; }
    public Guid TagId { get; set; }
}

public sealed class CustomerPortalMembership
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid OrganizationId { get; set; }
    public Guid CustomerId { get; set; }
    public Guid UserId { get; set; }
    public Guid? ContactId { get; set; }
    public DateTimeOffset CreatedAt { get; private set; } = DateTimeOffset.UtcNow;
}

public sealed class CustomerImportJob
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid OrganizationId { get; set; }
    public Guid? CreatedByUserId { get; set; }
    public string FileName { get; set; } = string.Empty;
    public int RowCount { get; set; }
    public int ImportedCount { get; set; }
    public int RejectedCount { get; set; }
    public DateTimeOffset CreatedAt { get; private set; } = DateTimeOffset.UtcNow;
}
