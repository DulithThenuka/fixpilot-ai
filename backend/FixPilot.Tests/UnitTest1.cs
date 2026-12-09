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

public sealed class ServiceRequestWorkflowTests
{
    [Fact]
    public void RequestMustBeReviewedBeforeItCanBeCompleted()
    {
        var request = new FixPilot.Domain.ServiceRequest
        {
            Status = FixPilot.Domain.RequestStatus.Assigned
        };

        Assert.Throws<InvalidOperationException>(() =>
            request.TransitionTo(FixPilot.Domain.RequestStatus.Completed));

        request.TransitionTo(FixPilot.Domain.RequestStatus.InProgress);
        request.TransitionTo(FixPilot.Domain.RequestStatus.CompletionSubmitted);
        request.TransitionTo(FixPilot.Domain.RequestStatus.Completed);

        Assert.Equal(FixPilot.Domain.RequestStatus.Completed, request.Status);
    }

    [Fact]
    public void CompletedRequestCannotBeReopenedOrReassigned()
    {
        var request = new FixPilot.Domain.ServiceRequest
        {
            Status = FixPilot.Domain.RequestStatus.CompletionSubmitted
        };
        request.TransitionTo(FixPilot.Domain.RequestStatus.Completed);

        Assert.Throws<InvalidOperationException>(() =>
            request.TransitionTo(FixPilot.Domain.RequestStatus.InProgress));
        Assert.Throws<InvalidOperationException>(() =>
            request.AssignTo(Guid.NewGuid()));
    }

    [Fact]
    public void AssignmentMovesOnlyAnUnstartedRequestIntoAssignedState()
    {
        var technicianId = Guid.NewGuid();
        var request = new FixPilot.Domain.ServiceRequest
        {
            Status = FixPilot.Domain.RequestStatus.Triaged
        };

        request.AssignTo(technicianId);

        Assert.Equal(technicianId, request.AssignedTechnicianId);
        Assert.Equal(FixPilot.Domain.RequestStatus.Assigned, request.Status);
        request.TransitionTo(FixPilot.Domain.RequestStatus.InProgress);
        Assert.Throws<InvalidOperationException>(() =>
            request.AssignTo(Guid.NewGuid()));
    }

    [Fact]
    public void ActivityRejectsOutOfRangeWorkMinutes()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new FixPilot.Domain.RequestActivity(
                Guid.NewGuid(),
                Guid.NewGuid(),
                Guid.NewGuid(),
                "Technician",
                "Technician",
                FixPilot.Domain.RequestActivityType.WorkUpdate,
                "Work completed",
                false,
                1441));
    }
}

public sealed class CustomerComplaintWorkflowTests
{
    [Fact]
    public void ComplaintRequiresResolutionBeforeItCanBeResolved()
    {
        var complaint = new FixPilot.Domain.CustomerComplaint();
        complaint.ChangeStatus(FixPilot.Domain.CustomerComplaintStatus.Open, null);
        complaint.ChangeStatus(
            FixPilot.Domain.CustomerComplaintStatus.UnderInvestigation, null);

        Assert.Throws<ArgumentException>(() =>
            complaint.ChangeStatus(FixPilot.Domain.CustomerComplaintStatus.Resolved, null));

        complaint.ChangeStatus(
            FixPilot.Domain.CustomerComplaintStatus.Resolved, "Replaced the faulty unit.");
        Assert.Equal("Replaced the faulty unit.", complaint.Resolution);
    }

    [Fact]
    public void ComplaintCannotSkipInvestigationOrReopenFromSubmitted()
    {
        var complaint = new FixPilot.Domain.CustomerComplaint();

        Assert.Throws<InvalidOperationException>(() =>
            complaint.ChangeStatus(FixPilot.Domain.CustomerComplaintStatus.Resolved, "Done"));
        Assert.Throws<InvalidOperationException>(() =>
            complaint.ChangeStatus(FixPilot.Domain.CustomerComplaintStatus.Reopened, null));
    }
}
