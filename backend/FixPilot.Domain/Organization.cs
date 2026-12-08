namespace FixPilot.Domain;

public sealed class Organization
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public string Name { get; private set; } = string.Empty;
    public string Slug { get; private set; } = string.Empty;
    public string BusinessType { get; private set; } = string.Empty;
    public string ContactEmail { get; private set; } = string.Empty;
    public string Phone { get; private set; } = string.Empty;
    public string Address { get; private set; } = string.Empty;
    public string TimeZoneId { get; private set; } = "UTC";
    public OrganizationStatus Status { get; private set; } = OrganizationStatus.Active;
    public DateTimeOffset CreatedAt { get; private set; } = DateTimeOffset.UtcNow;

    private Organization()
    {
    }

    public Organization(string name, string slug)
    {
        Name = name;
        Slug = slug;
    }

    public void UpdateName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Organization name is required.", nameof(name));

        Name = name.Trim();
    }

    public void UpdateProfile(
        string name,
        string businessType,
        string contactEmail,
        string phone,
        string address,
        string timeZoneId)
    {
        UpdateName(name);
        BusinessType = businessType.Trim();
        ContactEmail = contactEmail.Trim().ToLowerInvariant();
        Phone = phone.Trim();
        Address = address.Trim();
        TimeZoneId = timeZoneId.Trim();
    }

    public void ChangeStatus(OrganizationStatus status)
    {
        if (Status == OrganizationStatus.Archived && status != OrganizationStatus.Archived)
            throw new InvalidOperationException("Archived organizations cannot be reactivated.");

        Status = status;
    }
}

public enum OrganizationStatus
{
    Active,
    Suspended,
    Archived
}
