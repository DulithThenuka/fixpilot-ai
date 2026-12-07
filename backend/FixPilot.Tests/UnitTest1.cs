namespace FixPilot.Tests;

public class OrganizationTests
{
    [Fact]
    public void OrganizationRequiresNameAndSlug()
    {
        var organization = new FixPilot.Domain.Organization("Northstar Field Services", "northstar");

        Assert.Equal("Northstar Field Services", organization.Name);
        Assert.Equal("northstar", organization.Slug);
        Assert.NotEqual(Guid.Empty, organization.Id);
    }
}
