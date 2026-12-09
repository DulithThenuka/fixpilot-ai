using FixPilot.Domain;
using Microsoft.EntityFrameworkCore;

namespace FixPilot.Infrastructure;

public sealed class FixPilotDbContext(DbContextOptions<FixPilotDbContext> options)
    : DbContext(options)
{
    public DbSet<Organization> Organizations => Set<Organization>();
    public DbSet<User> Users => Set<User>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<CustomerContact> CustomerContacts => Set<CustomerContact>();
    public DbSet<CustomerSite> CustomerSites => Set<CustomerSite>();
    public DbSet<CustomerNote> CustomerNotes => Set<CustomerNote>();
    public DbSet<CustomerInteraction> CustomerInteractions => Set<CustomerInteraction>();
    public DbSet<CustomerComplaint> CustomerComplaints => Set<CustomerComplaint>();
    public DbSet<CustomerComplaintHistory> CustomerComplaintHistory => Set<CustomerComplaintHistory>();
    public DbSet<CustomerFeedback> CustomerFeedback => Set<CustomerFeedback>();
    public DbSet<CustomerTag> CustomerTags => Set<CustomerTag>();
    public DbSet<CustomerTagAssignment> CustomerTagAssignments => Set<CustomerTagAssignment>();
    public DbSet<CustomerPortalMembership> CustomerPortalMemberships => Set<CustomerPortalMembership>();
    public DbSet<CustomerImportJob> CustomerImportJobs => Set<CustomerImportJob>();
    public DbSet<Technician> Technicians => Set<Technician>();
    public DbSet<ServiceRequest> ServiceRequests => Set<ServiceRequest>();
    public DbSet<RequestActivity> RequestActivities => Set<RequestActivity>();
    public DbSet<OrganizationMembership> OrganizationMemberships => Set<OrganizationMembership>();
    public DbSet<OrganizationInvitation> OrganizationInvitations => Set<OrganizationInvitation>();
    public DbSet<Branch> Branches => Set<Branch>();
    public DbSet<BranchAccess> BranchAccess => Set<BranchAccess>();
    public DbSet<InvitationBranch> InvitationBranches => Set<InvitationBranch>();
    public DbSet<BusinessHour> BusinessHours => Set<BusinessHour>();
    public DbSet<OrganizationHoliday> OrganizationHolidays => Set<OrganizationHoliday>();
    public DbSet<ServiceCategory> ServiceCategories => Set<ServiceCategory>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var organization = modelBuilder.Entity<Organization>();
        organization.ToTable("organizations");
        organization.HasKey(item => item.Id);
        organization.Property(item => item.Name).HasMaxLength(200).IsRequired();
        organization.Property(item => item.Slug).HasMaxLength(100).IsRequired();
        organization.Property(item => item.BusinessType).HasMaxLength(120).IsRequired();
        organization.Property(item => item.ContactEmail).HasMaxLength(320).IsRequired();
        organization.Property(item => item.Phone).HasMaxLength(50).IsRequired();
        organization.Property(item => item.Address).HasMaxLength(500).IsRequired();
        organization.Property(item => item.TimeZoneId).HasMaxLength(100).IsRequired();
        organization.HasIndex(item => item.Slug).IsUnique();

        modelBuilder.Entity<User>(entity =>
        {
            entity.ToTable("users");
            entity.HasKey(item => item.Id);
            entity.Property(item => item.Name).HasMaxLength(200).IsRequired();
            entity.Property(item => item.Email).HasMaxLength(320).IsRequired();
            entity.Property(item => item.PasswordHash).IsRequired();
            entity.HasIndex(item => new { item.OrganizationId, item.Email }).IsUnique();
            entity.HasIndex(item => item.Email).IsUnique();
        });
        modelBuilder.Entity<OrganizationMembership>(entity =>
        {
            entity.ToTable("organization_memberships");
            entity.HasKey(item => item.Id);
            entity.HasIndex(item => new { item.UserId, item.OrganizationId }).IsUnique();
            entity.Property(item => item.IsAllBranches).HasDefaultValue(true);
            entity.HasOne(item => item.User)
                .WithMany(item => item.Memberships)
                .HasForeignKey(item => item.UserId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(item => item.Organization)
                .WithMany()
                .HasForeignKey(item => item.OrganizationId)
                .OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<Branch>(entity =>
        {
            entity.ToTable("branches");
            entity.HasKey(item => item.Id);
            entity.Property(item => item.Name).HasMaxLength(200).IsRequired();
            entity.Property(item => item.Code).HasMaxLength(40).IsRequired();
            entity.Property(item => item.Address).HasMaxLength(500).IsRequired();
            entity.Property(item => item.Phone).HasMaxLength(50).IsRequired();
            entity.HasIndex(item => new { item.OrganizationId, item.Code }).IsUnique();
            entity.HasOne(item => item.Organization)
                .WithMany()
                .HasForeignKey(item => item.OrganizationId)
                .OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<BranchAccess>(entity =>
        {
            entity.ToTable("branch_access");
            entity.HasKey(item => new { item.MembershipId, item.BranchId });
            entity.HasOne(item => item.Membership)
                .WithMany(item => item.BranchAccess)
                .HasForeignKey(item => item.MembershipId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(item => item.Branch)
                .WithMany()
                .HasForeignKey(item => item.BranchId)
                .OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<OrganizationInvitation>(entity =>
        {
            entity.ToTable("organization_invitations");
            entity.HasKey(item => item.Id);
            entity.Property(item => item.Email).HasMaxLength(320).IsRequired();
            entity.Property(item => item.TokenHash).HasMaxLength(64).IsRequired();
            entity.HasIndex(item => item.TokenHash).IsUnique();
            entity.HasIndex(item => new { item.OrganizationId, item.Email, item.Status });
            entity.HasOne(item => item.Organization)
                .WithMany()
                .HasForeignKey(item => item.OrganizationId)
                .OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<InvitationBranch>(entity =>
        {
            entity.ToTable("invitation_branches");
            entity.HasKey(item => new { item.InvitationId, item.BranchId });
            entity.HasOne(item => item.Invitation)
                .WithMany(item => item.Branches)
                .HasForeignKey(item => item.InvitationId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(item => item.Branch)
                .WithMany()
                .HasForeignKey(item => item.BranchId)
                .OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<BusinessHour>(entity =>
        {
            entity.ToTable("business_hours");
            entity.HasKey(item => item.Id);
            entity.Property(item => item.OpensAt).HasMaxLength(5).IsRequired();
            entity.Property(item => item.ClosesAt).HasMaxLength(5).IsRequired();
            entity.HasIndex(item => new { item.OrganizationId, item.DayOfWeek }).IsUnique();
            entity.HasOne(item => item.Organization)
                .WithMany()
                .HasForeignKey(item => item.OrganizationId)
                .OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<OrganizationHoliday>(entity =>
        {
            entity.ToTable("organization_holidays");
            entity.HasKey(item => item.Id);
            entity.Property(item => item.Name).HasMaxLength(200).IsRequired();
            entity.HasIndex(item => new { item.OrganizationId, item.Date }).IsUnique();
            entity.HasOne(item => item.Organization)
                .WithMany()
                .HasForeignKey(item => item.OrganizationId)
                .OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<ServiceCategory>(entity =>
        {
            entity.ToTable("service_categories");
            entity.HasKey(item => item.Id);
            entity.Property(item => item.Name).HasMaxLength(100).IsRequired();
            entity.Property(item => item.Description).HasMaxLength(500).IsRequired();
            entity.HasIndex(item => new { item.OrganizationId, item.Name }).IsUnique();
            entity.HasOne(item => item.Organization)
                .WithMany()
                .HasForeignKey(item => item.OrganizationId)
                .OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<Customer>(entity =>
        {
            entity.ToTable("customers");
            entity.HasKey(item => item.Id);
            entity.HasAlternateKey(item => new { item.Id, item.OrganizationId });
            entity.Property(item => item.Reference).HasMaxLength(50).IsRequired();
            entity.Property(item => item.Name).HasMaxLength(200).IsRequired();
            entity.Property(item => item.Email).HasMaxLength(320);
            entity.Property(item => item.Phone).HasMaxLength(50);
            entity.Property(item => item.Address).HasMaxLength(500);
            entity.Property(item => item.BillingAddress).HasMaxLength(500);
            entity.Property(item => item.Industry).HasMaxLength(100);
            entity.Property(item => item.PreferredLanguage).HasMaxLength(80);
            entity.Property(item => item.PreferredCommunicationMethod).HasMaxLength(40);
            entity.Property(item => item.Status).HasDefaultValue(CustomerStatus.Active);
            entity.HasIndex(item => new { item.OrganizationId, item.Reference }).IsUnique();
            entity.HasIndex(item => new { item.OrganizationId, item.Email });
        });
        modelBuilder.Entity<CustomerContact>(entity =>
        {
            entity.ToTable("customer_contacts");
            entity.HasKey(item => item.Id);
            entity.Property(item => item.FirstName).HasMaxLength(100).IsRequired();
            entity.Property(item => item.LastName).HasMaxLength(100).IsRequired();
            entity.Property(item => item.JobTitle).HasMaxLength(100);
            entity.Property(item => item.Department).HasMaxLength(100);
            entity.Property(item => item.Email).HasMaxLength(320);
            entity.Property(item => item.Phone).HasMaxLength(50);
            entity.Property(item => item.AlternativePhone).HasMaxLength(50);
            entity.Property(item => item.Role).HasMaxLength(40).IsRequired();
            entity.Property(item => item.PreferredCommunicationMethod).HasMaxLength(40).IsRequired();
            entity.HasIndex(item => new { item.CustomerId, item.IsActive });
            entity.HasOne<Customer>().WithMany()
                .HasForeignKey(item => new { item.CustomerId, item.OrganizationId })
                .HasPrincipalKey(item => new { item.Id, item.OrganizationId })
                .OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<CustomerSite>(entity =>
        {
            entity.ToTable("customer_sites");
            entity.HasKey(item => item.Id);
            entity.HasAlternateKey(item => new { item.Id, item.CustomerId, item.OrganizationId });
            entity.Property(item => item.Name).HasMaxLength(150).IsRequired();
            entity.Property(item => item.Code).HasMaxLength(50);
            entity.Property(item => item.Address).HasMaxLength(500).IsRequired();
            entity.Property(item => item.City).HasMaxLength(100).IsRequired();
            entity.Property(item => item.Country).HasMaxLength(100).IsRequired();
            entity.Property(item => item.ContactPerson).HasMaxLength(200);
            entity.Property(item => item.ContactNumber).HasMaxLength(50);
            entity.Property(item => item.OperatingHours).HasMaxLength(300);
            entity.Property(item => item.AccessInstructions).HasMaxLength(1000);
            entity.Property(item => item.SpecialRequirements).HasMaxLength(1000);
            entity.HasIndex(item => new { item.CustomerId, item.IsActive });
            entity.HasOne<Customer>().WithMany()
                .HasForeignKey(item => new { item.CustomerId, item.OrganizationId })
                .HasPrincipalKey(item => new { item.Id, item.OrganizationId })
                .OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<CustomerNote>(entity =>
        {
            entity.ToTable("customer_notes");
            entity.HasKey(item => item.Id);
            entity.Property(item => item.Body).HasMaxLength(4000).IsRequired();
            entity.HasIndex(item => new { item.CustomerId, item.CreatedAt });
            entity.HasOne<Customer>().WithMany()
                .HasForeignKey(item => new { item.CustomerId, item.OrganizationId })
                .HasPrincipalKey(item => new { item.Id, item.OrganizationId })
                .OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<CustomerInteraction>(entity =>
        {
            entity.ToTable("customer_interactions");
            entity.HasKey(item => item.Id);
            entity.Property(item => item.Channel).HasMaxLength(30).IsRequired();
            entity.Property(item => item.Subject).HasMaxLength(200).IsRequired();
            entity.Property(item => item.Summary).HasMaxLength(4000).IsRequired();
            entity.Property(item => item.Outcome).HasMaxLength(1000);
            entity.HasIndex(item => new { item.CustomerId, item.OccurredAt });
            entity.HasOne<Customer>().WithMany()
                .HasForeignKey(item => new { item.CustomerId, item.OrganizationId })
                .HasPrincipalKey(item => new { item.Id, item.OrganizationId })
                .OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<CustomerComplaint>(entity =>
        {
            entity.ToTable("customer_complaints");
            entity.HasKey(item => item.Id);
            entity.HasAlternateKey(item => new { item.Id, item.OrganizationId });
            entity.Property(item => item.Reference).HasMaxLength(50).IsRequired();
            entity.Property(item => item.Category).HasMaxLength(50).IsRequired();
            entity.Property(item => item.Description).HasMaxLength(4000).IsRequired();
            entity.Property(item => item.Resolution).HasMaxLength(4000);
            entity.HasIndex(item => new { item.OrganizationId, item.Reference }).IsUnique();
            entity.HasIndex(item => new { item.CustomerId, item.CreatedAt });
            entity.HasOne<Customer>().WithMany()
                .HasForeignKey(item => new { item.CustomerId, item.OrganizationId })
                .HasPrincipalKey(item => new { item.Id, item.OrganizationId })
                .OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<CustomerComplaintHistory>(entity =>
        {
            entity.ToTable("customer_complaint_history");
            entity.HasKey(item => item.Id);
            entity.Property(item => item.Note).HasMaxLength(2000).IsRequired();
            entity.HasIndex(item => new { item.ComplaintId, item.CreatedAt });
            entity.HasOne<CustomerComplaint>().WithMany()
                .HasForeignKey(item => new { item.ComplaintId, item.OrganizationId })
                .HasPrincipalKey(item => new { item.Id, item.OrganizationId })
                .OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<CustomerFeedback>(entity =>
        {
            entity.ToTable("customer_feedback");
            entity.HasKey(item => item.Id);
            entity.Property(item => item.Comment).HasMaxLength(2000);
            entity.HasIndex(item => new { item.OrganizationId, item.ServiceRequestId }).IsUnique();
            entity.HasIndex(item => new { item.CustomerId, item.CreatedAt });
            entity.HasOne<Customer>().WithMany()
                .HasForeignKey(item => new { item.CustomerId, item.OrganizationId })
                .HasPrincipalKey(item => new { item.Id, item.OrganizationId })
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<ServiceRequest>().WithMany()
                .HasForeignKey(item => new { item.ServiceRequestId, item.OrganizationId })
                .HasPrincipalKey(item => new { item.Id, item.OrganizationId })
                .OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<CustomerTag>(entity =>
        {
            entity.ToTable("customer_tags");
            entity.HasKey(item => item.Id);
            entity.HasAlternateKey(item => new { item.Id, item.OrganizationId });
            entity.Property(item => item.Name).HasMaxLength(50).IsRequired();
            entity.HasIndex(item => new { item.OrganizationId, item.Name }).IsUnique();
        });
        modelBuilder.Entity<CustomerTagAssignment>(entity =>
        {
            entity.ToTable("customer_tag_assignments");
            entity.HasKey(item => new { item.CustomerId, item.TagId });
            entity.HasOne<Customer>().WithMany()
                .HasForeignKey(item => new { item.CustomerId, item.OrganizationId })
                .HasPrincipalKey(item => new { item.Id, item.OrganizationId })
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<CustomerTag>().WithMany()
                .HasForeignKey(item => new { item.TagId, item.OrganizationId })
                .HasPrincipalKey(item => new { item.Id, item.OrganizationId })
                .OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<CustomerPortalMembership>(entity =>
        {
            entity.ToTable("customer_portal_memberships");
            entity.HasKey(item => item.Id);
            entity.HasIndex(item => new { item.UserId, item.OrganizationId }).IsUnique();
            entity.HasOne<Customer>().WithMany()
                .HasForeignKey(item => new { item.CustomerId, item.OrganizationId })
                .HasPrincipalKey(item => new { item.Id, item.OrganizationId })
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<User>().WithMany()
                .HasForeignKey(item => new { item.UserId, item.OrganizationId })
                .HasPrincipalKey(item => new { item.Id, item.OrganizationId })
                .OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<CustomerImportJob>(entity =>
        {
            entity.ToTable("customer_import_jobs");
            entity.HasKey(item => item.Id);
            entity.Property(item => item.FileName).HasMaxLength(255).IsRequired();
            entity.HasIndex(item => new { item.OrganizationId, item.CreatedAt });
        });
        modelBuilder.Entity<Technician>(entity =>
        {
            entity.ToTable("technicians");
            entity.HasKey(item => item.Id);
            entity.Property(item => item.Name).HasMaxLength(200).IsRequired();
            entity.Property(item => item.Email).HasMaxLength(320);
            entity.Property(item => item.Phone).HasMaxLength(50);
            entity.Property(item => item.Skills).HasMaxLength(500);
        });
        modelBuilder.Entity<ServiceRequest>(entity =>
        {
            entity.ToTable("service_requests");
            entity.HasKey(item => item.Id);
            entity.Property(item => item.Reference).HasMaxLength(30).IsRequired();
            entity.Property(item => item.Title).HasMaxLength(300).IsRequired();
            entity.Property(item => item.Description).IsRequired();
            entity.Property(item => item.Category).HasMaxLength(100).IsRequired();
            entity.Property(item => item.ResolutionSummary).HasMaxLength(2000);
            entity.HasIndex(item => new { item.OrganizationId, item.Reference }).IsUnique();
            entity.HasOne(item => item.Customer)
                .WithMany()
                .HasForeignKey(item => item.CustomerId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(item => item.AssignedTechnician)
                .WithMany()
                .HasForeignKey(item => item.AssignedTechnicianId)
                .OnDelete(DeleteBehavior.SetNull);
        });
        modelBuilder.Entity<RequestActivity>(entity =>
        {
            entity.ToTable("request_activities");
            entity.HasKey(item => item.Id);
            entity.Property(item => item.ActorName).HasMaxLength(200).IsRequired();
            entity.Property(item => item.ActorRole).HasMaxLength(40).IsRequired();
            entity.Property(item => item.Message).HasMaxLength(2000).IsRequired();
            entity.HasIndex(item => new { item.ServiceRequestId, item.CreatedAt });
            entity.HasOne(item => item.Organization)
                .WithMany()
                .HasForeignKey(item => item.OrganizationId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(item => item.ServiceRequest)
                .WithMany()
                .HasForeignKey(item => item.ServiceRequestId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }

}
