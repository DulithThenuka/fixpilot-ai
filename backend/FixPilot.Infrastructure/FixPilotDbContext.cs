using FixPilot.Domain;
using Microsoft.EntityFrameworkCore;

namespace FixPilot.Infrastructure;

public sealed class FixPilotDbContext(DbContextOptions<FixPilotDbContext> options)
    : DbContext(options)
{
    public DbSet<Organization> Organizations => Set<Organization>();
    public DbSet<User> Users => Set<User>();
    public DbSet<Customer> Customers => Set<Customer>();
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
            entity.Property(item => item.Name).HasMaxLength(200).IsRequired();
            entity.Property(item => item.Email).HasMaxLength(320);
            entity.Property(item => item.Phone).HasMaxLength(50);
            entity.Property(item => item.Address).HasMaxLength(500);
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
