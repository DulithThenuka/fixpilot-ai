namespace FixPilot.Domain;

public sealed class Organization
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public string Name { get; private set; } = string.Empty;
    public string Slug { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; private set; } = DateTimeOffset.UtcNow;

    private Organization()
    {
    }

    public Organization(string name, string slug)
    {
        Name = name;
        Slug = slug;
    }
}
