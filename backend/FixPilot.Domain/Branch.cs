namespace FixPilot.Domain;

public sealed class Branch
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid OrganizationId { get; private set; }
    public Organization? Organization { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string Code { get; private set; } = string.Empty;
    public string Address { get; private set; } = string.Empty;
    public string Phone { get; private set; } = string.Empty;
    public bool IsActive { get; private set; } = true;
    public DateTimeOffset CreatedAt { get; private set; } = DateTimeOffset.UtcNow;

    private Branch()
    {
    }

    public Branch(Guid organizationId, string name, string code, string address, string phone)
    {
        OrganizationId = organizationId;
        Update(name, code, address, phone, true);
    }

    public void Update(string name, string code, string address, string phone, bool isActive)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Branch name is required.", nameof(name));

        Name = name.Trim();
        Code = code.Trim().ToUpperInvariant();
        Address = address.Trim();
        Phone = phone.Trim();
        IsActive = isActive;
    }

    public void Deactivate() => IsActive = false;
}

public sealed class BusinessHour
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid OrganizationId { get; private set; }
    public Organization? Organization { get; private set; }
    public int DayOfWeek { get; private set; }
    public string OpensAt { get; private set; } = "09:00";
    public string ClosesAt { get; private set; } = "17:00";
    public bool IsClosed { get; private set; }

    private BusinessHour()
    {
    }

    public BusinessHour(Guid organizationId, int dayOfWeek, string opensAt, string closesAt, bool isClosed)
    {
        OrganizationId = organizationId;
        DayOfWeek = dayOfWeek;
        OpensAt = opensAt;
        ClosesAt = closesAt;
        IsClosed = isClosed;
    }
}

public sealed class OrganizationHoliday
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid OrganizationId { get; private set; }
    public Organization? Organization { get; private set; }
    public DateOnly Date { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; private set; } = DateTimeOffset.UtcNow;

    private OrganizationHoliday()
    {
    }

    public OrganizationHoliday(Guid organizationId, DateOnly date, string name)
    {
        OrganizationId = organizationId;
        Date = date;
        Name = name.Trim();
    }
}

public sealed class ServiceCategory
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid OrganizationId { get; private set; }
    public Organization? Organization { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string Description { get; private set; } = string.Empty;
    public bool IsActive { get; private set; } = true;
    public int SortOrder { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; } = DateTimeOffset.UtcNow;

    private ServiceCategory()
    {
    }

    public ServiceCategory(Guid organizationId, string name, string description, int sortOrder)
    {
        OrganizationId = organizationId;
        Update(name, description, true, sortOrder);
    }

    public void Update(string name, string description, bool isActive, int sortOrder)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Category name is required.", nameof(name));

        Name = name.Trim();
        Description = description.Trim();
        IsActive = isActive;
        SortOrder = sortOrder;
    }
}
