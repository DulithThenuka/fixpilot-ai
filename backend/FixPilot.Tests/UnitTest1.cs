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

    [Fact]
    public void UpdateNameTrimsWhitespace()
    {
        var organization = new FixPilot.Domain.Organization("Northstar", "northstar");

        organization.UpdateName("  Harbor Services  ");

        Assert.Equal("Harbor Services", organization.Name);
    }

    [Fact]
    public void UpdateNameRejectsBlankNames()
    {
        var organization = new FixPilot.Domain.Organization("Northstar", "northstar");

        Assert.Throws<ArgumentException>(() => organization.UpdateName("   "));
    }

    [Fact]
    public void UpdateProfileNormalizesContactEmail()
    {
        var organization = new FixPilot.Domain.Organization("Northstar", "northstar");

        organization.UpdateProfile("Harbor Services", "Facilities", "  OPS@HARBOR.COM ",
            " 555-0100 ", " Colombo ", "Asia/Colombo");

        Assert.Equal("ops@harbor.com", organization.ContactEmail);
        Assert.Equal("Colombo", organization.Address);
        Assert.Equal("Asia/Colombo", organization.TimeZoneId);
    }

    [Fact]
    public void ArchivedOrganizationCannotBeReactivated()
    {
        var organization = new FixPilot.Domain.Organization("Northstar", "northstar");

        organization.ChangeStatus(FixPilot.Domain.OrganizationStatus.Archived);

        Assert.Throws<InvalidOperationException>(() =>
            organization.ChangeStatus(FixPilot.Domain.OrganizationStatus.Active));
    }
}

public sealed class OrganizationMembershipTests
{
    [Fact]
    public void OwnerCannotBeDemotedThroughMembershipUpdate()
    {
        var membership = new FixPilot.Domain.OrganizationMembership(
            Guid.NewGuid(), Guid.NewGuid(), FixPilot.Domain.UserRole.Owner);

        Assert.Throws<InvalidOperationException>(() => membership.Update(
            FixPilot.Domain.UserRole.Manager,
            FixPilot.Domain.MembershipStatus.Active,
            true));
    }

    [Fact]
    public void InvitationCannotBeAcceptedAfterExpiry()
    {
        var invitation = new FixPilot.Domain.OrganizationInvitation(
            Guid.NewGuid(), Guid.NewGuid(), "staff@example.com",
            FixPilot.Domain.UserRole.Manager, "token-hash", DateTimeOffset.UtcNow.AddMinutes(-1));

        Assert.Throws<InvalidOperationException>(() => invitation.Accept(DateTimeOffset.UtcNow));
    }
}
