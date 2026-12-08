using Microsoft.EntityFrameworkCore;

namespace FixPilot.Infrastructure;

public static class ModuleOneSchemaInitializer
{
    public static async Task InitializeAsync(FixPilotDbContext db, CancellationToken cancellationToken = default)
    {
        await db.Database.EnsureCreatedAsync(cancellationToken);
        await db.Database.ExecuteSqlRawAsync(
            """
            ALTER TABLE organizations
                ADD COLUMN IF NOT EXISTS "BusinessType" character varying(120) NOT NULL DEFAULT '',
                ADD COLUMN IF NOT EXISTS "ContactEmail" character varying(320) NOT NULL DEFAULT '',
                ADD COLUMN IF NOT EXISTS "Phone" character varying(50) NOT NULL DEFAULT '',
                ADD COLUMN IF NOT EXISTS "Address" character varying(500) NOT NULL DEFAULT '',
                ADD COLUMN IF NOT EXISTS "TimeZoneId" character varying(100) NOT NULL DEFAULT 'UTC',
                ADD COLUMN IF NOT EXISTS "Status" integer NOT NULL DEFAULT 0;

            CREATE UNIQUE INDEX IF NOT EXISTS "IX_users_Email" ON users ("Email");

            CREATE TABLE IF NOT EXISTS organization_memberships (
                "Id" uuid NOT NULL PRIMARY KEY,
                "UserId" uuid NOT NULL REFERENCES users ("Id") ON DELETE CASCADE,
                "OrganizationId" uuid NOT NULL REFERENCES organizations ("Id") ON DELETE CASCADE,
                "Role" integer NOT NULL,
                "Status" integer NOT NULL DEFAULT 0,
                "IsAllBranches" boolean NOT NULL DEFAULT true,
                "CreatedAt" timestamp with time zone NOT NULL,
                CONSTRAINT "AK_organization_memberships_UserId_OrganizationId"
                    UNIQUE ("UserId", "OrganizationId")
            );
            ALTER TABLE organization_memberships
                ADD COLUMN IF NOT EXISTS "IsAllBranches" boolean NOT NULL DEFAULT true;

            CREATE TABLE IF NOT EXISTS branches (
                "Id" uuid NOT NULL PRIMARY KEY,
                "OrganizationId" uuid NOT NULL REFERENCES organizations ("Id") ON DELETE CASCADE,
                "Name" character varying(200) NOT NULL,
                "Code" character varying(40) NOT NULL,
                "Address" character varying(500) NOT NULL,
                "Phone" character varying(50) NOT NULL,
                "IsActive" boolean NOT NULL DEFAULT true,
                "CreatedAt" timestamp with time zone NOT NULL
            );
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_branches_OrganizationId_Code"
                ON branches ("OrganizationId", "Code");

            CREATE TABLE IF NOT EXISTS branch_access (
                "MembershipId" uuid NOT NULL REFERENCES organization_memberships ("Id") ON DELETE CASCADE,
                "BranchId" uuid NOT NULL REFERENCES branches ("Id") ON DELETE CASCADE,
                PRIMARY KEY ("MembershipId", "BranchId")
            );

            CREATE TABLE IF NOT EXISTS organization_invitations (
                "Id" uuid NOT NULL PRIMARY KEY,
                "OrganizationId" uuid NOT NULL REFERENCES organizations ("Id") ON DELETE CASCADE,
                "InvitedByUserId" uuid NOT NULL,
                "Email" character varying(320) NOT NULL,
                "Role" integer NOT NULL,
                "TokenHash" character varying(64) NOT NULL,
                "Status" integer NOT NULL DEFAULT 0,
                "CreatedAt" timestamp with time zone NOT NULL,
                "ExpiresAt" timestamp with time zone NOT NULL,
                "AcceptedAt" timestamp with time zone NULL
            );
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_organization_invitations_TokenHash"
                ON organization_invitations ("TokenHash");
            CREATE INDEX IF NOT EXISTS "IX_organization_invitations_OrganizationId_Email_Status"
                ON organization_invitations ("OrganizationId", "Email", "Status");

            CREATE TABLE IF NOT EXISTS invitation_branches (
                "InvitationId" uuid NOT NULL REFERENCES organization_invitations ("Id") ON DELETE CASCADE,
                "BranchId" uuid NOT NULL REFERENCES branches ("Id") ON DELETE CASCADE,
                PRIMARY KEY ("InvitationId", "BranchId")
            );

            CREATE TABLE IF NOT EXISTS business_hours (
                "Id" uuid NOT NULL PRIMARY KEY,
                "OrganizationId" uuid NOT NULL REFERENCES organizations ("Id") ON DELETE CASCADE,
                "DayOfWeek" integer NOT NULL,
                "OpensAt" character varying(5) NOT NULL,
                "ClosesAt" character varying(5) NOT NULL,
                "IsClosed" boolean NOT NULL
            );
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_business_hours_OrganizationId_DayOfWeek"
                ON business_hours ("OrganizationId", "DayOfWeek");

            CREATE TABLE IF NOT EXISTS organization_holidays (
                "Id" uuid NOT NULL PRIMARY KEY,
                "OrganizationId" uuid NOT NULL REFERENCES organizations ("Id") ON DELETE CASCADE,
                "Date" date NOT NULL,
                "Name" character varying(200) NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL
            );
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_organization_holidays_OrganizationId_Date"
                ON organization_holidays ("OrganizationId", "Date");

            CREATE TABLE IF NOT EXISTS service_categories (
                "Id" uuid NOT NULL PRIMARY KEY,
                "OrganizationId" uuid NOT NULL REFERENCES organizations ("Id") ON DELETE CASCADE,
                "Name" character varying(100) NOT NULL,
                "Description" character varying(500) NOT NULL,
                "IsActive" boolean NOT NULL DEFAULT true,
                "SortOrder" integer NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL
            );
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_service_categories_OrganizationId_Name"
                ON service_categories ("OrganizationId", "Name");
            """,
            cancellationToken);

        await db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO organization_memberships ("Id", "UserId", "OrganizationId", "Role", "Status", "CreatedAt")
            SELECT gen_random_uuid(), u."Id", u."OrganizationId", u."Role", 0, u."CreatedAt"
            FROM users u
            WHERE NOT EXISTS (
                SELECT 1
                FROM organization_memberships m
                WHERE m."UserId" = u."Id" AND m."OrganizationId" = u."OrganizationId"
            );
            """,
            cancellationToken);
    }
}
