namespace FixPilot.Domain;

public enum CustomerType
{
    Individual,
    Corporate
}

public enum CustomerStatus
{
    Active,
    Inactive,
    Former
}

public sealed class Customer
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid OrganizationId { get; set; }
    public Organization? Organization { get; set; }
    public string Reference { get; set; } = string.Empty;
    public CustomerType Type { get; set; } = CustomerType.Corporate;
    public string Name { get; set; } = string.Empty;
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string Address { get; set; } = string.Empty;
    public string? BillingAddress { get; set; }
    public string? Industry { get; set; }
    public CustomerStatus Status { get; set; } = CustomerStatus.Active;
    public string? PreferredLanguage { get; set; }
    public string? PreferredCommunicationMethod { get; set; }
    public Guid? AccountManagerUserId { get; set; }
    public DateTimeOffset CreatedAt { get; private set; } = DateTimeOffset.UtcNow;
}
