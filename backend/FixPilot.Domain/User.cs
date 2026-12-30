namespace FixPilot.Domain;

public enum UserRole
{
    Admin,
    Manager,
    Technician,
    Customer,
    Owner
}

public enum MembershipStatus
{
    Active,
    Suspended,
    Removed
}

public enum InvitationStatus
{
    Pending,
    Accepted,
    Revoked
}

public sealed class User
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid OrganizationId { get; set; }
    public Organization? Organization { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public UserRole Role { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset? EmailVerifiedAt { get; set; }
    public int FailedLoginAttempts { get; set; }
    public DateTimeOffset? LockoutEndsAt { get; set; }
    public bool IsMfaEnabled { get; set; }
    public string? MfaSecretProtected { get; set; }
    public string? PendingMfaSecretProtected { get; set; }
    public DateTimeOffset CreatedAt { get; private set; } = DateTimeOffset.UtcNow;
    public ICollection<OrganizationMembership> Memberships { get; } = new List<OrganizationMembership>();
}

public sealed class OrganizationMembership
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid UserId { get; private set; }
    public User? User { get; private set; }
    public Guid OrganizationId { get; private set; }
    public Organization? Organization { get; private set; }
    public Guid? CustomRoleId { get; private set; }
    public OrganizationCustomRole? CustomRole { get; private set; }
    public UserRole Role { get; private set; }
    public MembershipStatus Status { get; private set; } = MembershipStatus.Active;
    public bool IsAllBranches { get; private set; } = true;
    public DateTimeOffset CreatedAt { get; private set; } = DateTimeOffset.UtcNow;
    public ICollection<BranchAccess> BranchAccess { get; } = new List<BranchAccess>();

    private OrganizationMembership()
    {
    }

    public OrganizationMembership(
        Guid userId,
        Guid organizationId,
        UserRole role,
        bool isAllBranches = true)
    {
        UserId = userId;
        OrganizationId = organizationId;
        Role = role;
        IsAllBranches = isAllBranches;
    }

    public void Update(UserRole role, MembershipStatus status, bool isAllBranches)
    {
        if (Role == UserRole.Owner && role != UserRole.Owner)
            throw new InvalidOperationException("The organization owner role cannot be changed here.");

        Role = role;
        Status = status;
        IsAllBranches = isAllBranches;
    }

    public void SetCustomRole(Guid? customRoleId) => CustomRoleId = customRoleId;
}

public sealed class OrganizationCustomRole
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid OrganizationId { get; set; }
    public string Name { get; private set; } = string.Empty;
    public UserRole BaseRole { get; private set; }
    public bool IsActive { get; private set; } = true;
    public DateTimeOffset CreatedAt { get; private set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; private set; } = DateTimeOffset.UtcNow;

    private OrganizationCustomRole()
    {
    }

    public OrganizationCustomRole(Guid organizationId, string name, UserRole baseRole)
    {
        OrganizationId = organizationId;
        Update(name, baseRole, true);
    }

    public void Update(string name, UserRole baseRole, bool isActive)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Custom role name is required.", nameof(name));
        if (baseRole is not (UserRole.Manager or UserRole.Technician))
            throw new ArgumentException(
                "Custom roles must be based on Manager or Technician.", nameof(baseRole));

        Name = name.Trim();
        BaseRole = baseRole;
        IsActive = isActive;
        UpdatedAt = DateTimeOffset.UtcNow;
    }
}

public sealed class BranchAccess
{
    public Guid MembershipId { get; private set; }
    public OrganizationMembership? Membership { get; private set; }
    public Guid BranchId { get; private set; }
    public Branch? Branch { get; private set; }

    private BranchAccess()
    {
    }

    public BranchAccess(Guid membershipId, Guid branchId)
    {
        MembershipId = membershipId;
        BranchId = branchId;
    }
}

public sealed class OrganizationInvitation
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid OrganizationId { get; private set; }
    public Organization? Organization { get; private set; }
    public Guid InvitedByUserId { get; private set; }
    public string Email { get; private set; } = string.Empty;
    public UserRole Role { get; private set; }
    public string TokenHash { get; private set; } = string.Empty;
    public InvitationStatus Status { get; private set; } = InvitationStatus.Pending;
    public DateTimeOffset CreatedAt { get; private set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset ExpiresAt { get; private set; }
    public DateTimeOffset? AcceptedAt { get; private set; }
    public ICollection<InvitationBranch> Branches { get; } = new List<InvitationBranch>();

    private OrganizationInvitation()
    {
    }

    public OrganizationInvitation(
        Guid organizationId,
        Guid invitedByUserId,
        string email,
        UserRole role,
        string tokenHash,
        DateTimeOffset expiresAt)
    {
        OrganizationId = organizationId;
        InvitedByUserId = invitedByUserId;
        Email = email.Trim().ToLowerInvariant();
        Role = role;
        TokenHash = tokenHash;
        ExpiresAt = expiresAt;
    }

    public void Accept(DateTimeOffset now)
    {
        if (Status != InvitationStatus.Pending || ExpiresAt <= now)
            throw new InvalidOperationException("This invitation is no longer valid.");

        Status = InvitationStatus.Accepted;
        AcceptedAt = now;
    }

    public void Revoke()
    {
        if (Status != InvitationStatus.Pending)
            throw new InvalidOperationException("Only pending invitations can be revoked.");

        Status = InvitationStatus.Revoked;
    }
}

public sealed class InvitationBranch
{
    public Guid InvitationId { get; private set; }
    public OrganizationInvitation? Invitation { get; private set; }
    public Guid BranchId { get; private set; }
    public Branch? Branch { get; private set; }

    private InvitationBranch()
    {
    }

    public InvitationBranch(Guid invitationId, Guid branchId)
    {
        InvitationId = invitationId;
        BranchId = branchId;
    }
}
