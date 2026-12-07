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

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var organization = modelBuilder.Entity<Organization>();
        organization.ToTable("organizations");
        organization.HasKey(item => item.Id);
        organization.Property(item => item.Name).HasMaxLength(200).IsRequired();
        organization.Property(item => item.Slug).HasMaxLength(100).IsRequired();
        organization.HasIndex(item => item.Slug).IsUnique();

        modelBuilder.Entity<User>(entity =>
        {
            entity.ToTable("users");
            entity.HasKey(item => item.Id);
            entity.Property(item => item.Name).HasMaxLength(200).IsRequired();
            entity.Property(item => item.Email).HasMaxLength(320).IsRequired();
            entity.Property(item => item.PasswordHash).IsRequired();
            entity.HasIndex(item => new { item.OrganizationId, item.Email }).IsUnique();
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
    }

}
