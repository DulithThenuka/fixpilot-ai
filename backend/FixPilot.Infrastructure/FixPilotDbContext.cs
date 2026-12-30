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
    public DbSet<ServiceRequestComment> ServiceRequestComments => Set<ServiceRequestComment>();
    public DbSet<ServiceRequestAttachment> ServiceRequestAttachments => Set<ServiceRequestAttachment>();
    public DbSet<ServiceRequestSlaPolicy> ServiceRequestSlaPolicies => Set<ServiceRequestSlaPolicy>();
    public DbSet<ServiceRequestSlaEvent> ServiceRequestSlaEvents => Set<ServiceRequestSlaEvent>();
    public DbSet<AuthActionToken> AuthActionTokens => Set<AuthActionToken>();
    public DbSet<AuthSession> AuthSessions => Set<AuthSession>();
    public DbSet<AuthRefreshToken> AuthRefreshTokens => Set<AuthRefreshToken>();
    public DbSet<LoginSecurityEvent> LoginSecurityEvents => Set<LoginSecurityEvent>();
    public DbSet<OrganizationRolePermission> OrganizationRolePermissions => Set<OrganizationRolePermission>();
    public DbSet<OrganizationMembership> OrganizationMemberships => Set<OrganizationMembership>();
    public DbSet<OrganizationCustomRole> OrganizationCustomRoles => Set<OrganizationCustomRole>();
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
            entity.Property(item => item.IsActive).HasDefaultValue(true);
            entity.Property(item => item.MfaSecretProtected).HasMaxLength(1000);
            entity.Property(item => item.PendingMfaSecretProtected).HasMaxLength(1000);
            entity.HasIndex(item => new { item.OrganizationId, item.Email }).IsUnique();
            entity.HasIndex(item => item.Email).IsUnique();
            entity.HasAlternateKey(item => new { item.Id, item.OrganizationId });
        });
        modelBuilder.Entity<OrganizationMembership>(entity =>
        {
            entity.ToTable("organization_memberships");
            entity.HasKey(item => item.Id);
            entity.HasIndex(item => new { item.UserId, item.OrganizationId }).IsUnique();
            entity.Property(item => item.IsAllBranches).HasDefaultValue(true);
            entity.HasOne(item => item.CustomRole)
                .WithMany()
                .HasForeignKey(item => new { item.CustomRoleId, item.OrganizationId })
                .HasPrincipalKey(item => new { item.Id, item.OrganizationId })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(item => item.User)
                .WithMany(item => item.Memberships)
                .HasForeignKey(item => item.UserId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(item => item.Organization)
                .WithMany()
                .HasForeignKey(item => item.OrganizationId)
                .OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<OrganizationCustomRole>(entity =>
        {
            entity.ToTable("organization_custom_roles");
            entity.HasKey(item => item.Id);
            entity.Property(item => item.Name).HasMaxLength(80).IsRequired();
            entity.HasIndex(item => new { item.OrganizationId, item.Name }).IsUnique();
            entity.HasAlternateKey(item => new { item.Id, item.OrganizationId });
            entity.HasOne<Organization>().WithMany()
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
            entity.Property(item => item.RequestType).HasMaxLength(60).IsRequired();
            entity.Property(item => item.ClassificationMethod).HasMaxLength(40).IsRequired();
            entity.Property(item => item.SlaPauseReason).HasMaxLength(500);
            entity.Property(item => item.CancellationReason).HasMaxLength(1000);
            entity.Property(item => item.ResolutionSummary).HasMaxLength(2000);
            entity.HasIndex(item => new { item.OrganizationId, item.Reference }).IsUnique();
            entity.HasAlternateKey(item => new { item.Id, item.OrganizationId });
            entity.HasIndex(item => new { item.OrganizationId, item.Status, item.CreatedAt });
            entity.HasIndex(item => new { item.OrganizationId, item.Priority, item.ResolutionDueAt });
            entity.HasOne(item => item.Customer)
                .WithMany()
                .HasForeignKey(item => new { item.CustomerId, item.OrganizationId })
                .HasPrincipalKey(item => new { item.Id, item.OrganizationId })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<CustomerSite>().WithMany()
                .HasForeignKey(item => new { item.CustomerSiteId, item.CustomerId, item.OrganizationId })
                .HasPrincipalKey(item => new { item.Id, item.CustomerId, item.OrganizationId })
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
        modelBuilder.Entity<ServiceRequestComment>(entity =>
        {
            entity.ToTable("service_request_comments");
            entity.HasKey(item => item.Id);
            entity.Property(item => item.AuthorName).HasMaxLength(200).IsRequired();
            entity.Property(item => item.AuthorRole).HasMaxLength(40).IsRequired();
            entity.Property(item => item.Body).HasMaxLength(4000).IsRequired();
            entity.HasIndex(item => new { item.ServiceRequestId, item.CreatedAt });
            entity.HasOne<ServiceRequest>().WithMany()
                .HasForeignKey(item => new { item.ServiceRequestId, item.OrganizationId })
                .HasPrincipalKey(item => new { item.Id, item.OrganizationId })
                .OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<ServiceRequestAttachment>(entity =>
        {
            entity.ToTable("service_request_attachments");
            entity.HasKey(item => item.Id);
            entity.Property(item => item.FileName).HasMaxLength(255).IsRequired();
            entity.Property(item => item.ContentType).HasMaxLength(120).IsRequired();
            entity.Property(item => item.Content).IsRequired();
            entity.HasIndex(item => new { item.ServiceRequestId, item.CreatedAt });
            entity.HasOne<ServiceRequest>().WithMany()
                .HasForeignKey(item => new { item.ServiceRequestId, item.OrganizationId })
                .HasPrincipalKey(item => new { item.Id, item.OrganizationId })
                .OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<ServiceRequestSlaPolicy>(entity =>
        {
            entity.ToTable("service_request_sla_policies");
            entity.HasKey(item => item.Id);
            entity.HasIndex(item => new { item.OrganizationId, item.Priority }).IsUnique();
            entity.HasOne<Organization>().WithMany()
                .HasForeignKey(item => item.OrganizationId)
                .OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<ServiceRequestSlaEvent>(entity =>
        {
            entity.ToTable("service_request_sla_events");
            entity.HasKey(item => item.Id);
            entity.Property(item => item.Type).HasMaxLength(40).IsRequired();
            entity.Property(item => item.Details).HasMaxLength(1000).IsRequired();
            entity.HasIndex(item => new { item.ServiceRequestId, item.CreatedAt });
            entity.HasOne<ServiceRequest>().WithMany()
                .HasForeignKey(item => new { item.ServiceRequestId, item.OrganizationId })
                .HasPrincipalKey(item => new { item.Id, item.OrganizationId })
                .OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<AuthActionToken>(entity =>
        {
            entity.ToTable("auth_action_tokens");
            entity.HasKey(item => item.Id);
            entity.Property(item => item.TokenHash).HasMaxLength(64).IsRequired();
            entity.HasIndex(item => item.TokenHash).IsUnique();
            entity.HasIndex(item => new { item.UserId, item.Purpose, item.ExpiresAt });
            entity.HasOne<User>().WithMany()
                .HasForeignKey(item => item.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<AuthSession>(entity =>
        {
            entity.ToTable("auth_sessions");
            entity.HasKey(item => item.Id);
            entity.Property(item => item.UserAgent).HasMaxLength(500).IsRequired();
            entity.Property(item => item.IpAddress).HasMaxLength(80).IsRequired();
            entity.Property(item => item.RevokeReason).HasMaxLength(100);
            entity.HasIndex(item => new { item.UserId, item.RevokedAt, item.ExpiresAt });
            entity.HasOne<OrganizationMembership>().WithMany()
                .HasForeignKey(item => item.MembershipId)
                .OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<AuthRefreshToken>(entity =>
        {
            entity.ToTable("auth_refresh_tokens");
            entity.HasKey(item => item.Id);
            entity.Property(item => item.TokenHash).HasMaxLength(64).IsRequired();
            entity.HasIndex(item => item.TokenHash).IsUnique();
            entity.HasIndex(item => new { item.SessionId, item.ExpiresAt });
            entity.HasOne<AuthSession>().WithMany()
                .HasForeignKey(item => item.SessionId)
                .OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<LoginSecurityEvent>(entity =>
        {
            entity.ToTable("login_security_events");
            entity.HasKey(item => item.Id);
            entity.Property(item => item.Email).HasMaxLength(320).IsRequired();
            entity.Property(item => item.IpAddress).HasMaxLength(80).IsRequired();
            entity.Property(item => item.UserAgent).HasMaxLength(500).IsRequired();
            entity.Property(item => item.Details).HasMaxLength(1000).IsRequired();
            entity.HasIndex(item => new { item.Email, item.CreatedAt });
            entity.HasIndex(item => new { item.IpAddress, item.CreatedAt });
        });
        modelBuilder.Entity<OrganizationRolePermission>(entity =>
        {
            entity.ToTable("organization_role_permissions");
            entity.HasKey(item => new { item.OrganizationId, item.Role, item.Permission });
            entity.Property(item => item.Role).HasMaxLength(40).IsRequired();
            entity.Property(item => item.Permission).HasMaxLength(100).IsRequired();
            entity.HasOne<Organization>().WithMany()
                .HasForeignKey(item => item.OrganizationId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }

}
