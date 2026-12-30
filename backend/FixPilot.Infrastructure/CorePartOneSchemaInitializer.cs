using Microsoft.EntityFrameworkCore;

namespace FixPilot.Infrastructure;

public static class CorePartOneSchemaInitializer
{
    public static Task InitializeAsync(
        FixPilotDbContext db,
        CancellationToken cancellationToken = default) =>
        db.Database.ExecuteSqlRawAsync(
            """
            ALTER TABLE users
                ADD COLUMN IF NOT EXISTS "IsActive" boolean NOT NULL DEFAULT true,
                ADD COLUMN IF NOT EXISTS "EmailVerifiedAt" timestamp with time zone NULL,
                ADD COLUMN IF NOT EXISTS "FailedLoginAttempts" integer NOT NULL DEFAULT 0,
                ADD COLUMN IF NOT EXISTS "LockoutEndsAt" timestamp with time zone NULL,
                ADD COLUMN IF NOT EXISTS "IsMfaEnabled" boolean NOT NULL DEFAULT false,
                ADD COLUMN IF NOT EXISTS "MfaSecretProtected" character varying(1000),
                ADD COLUMN IF NOT EXISTS "PendingMfaSecretProtected" character varying(1000);

            CREATE TABLE IF NOT EXISTS organization_custom_roles (
                "Id" uuid NOT NULL PRIMARY KEY,
                "OrganizationId" uuid NOT NULL REFERENCES organizations ("Id") ON DELETE CASCADE,
                "Name" character varying(80) NOT NULL,
                "BaseRole" integer NOT NULL,
                "IsActive" boolean NOT NULL DEFAULT true,
                "CreatedAt" timestamp with time zone NOT NULL,
                "UpdatedAt" timestamp with time zone NOT NULL,
                CONSTRAINT "AK_organization_custom_roles_Id_OrganizationId"
                    UNIQUE ("Id", "OrganizationId"),
                CONSTRAINT "AK_organization_custom_roles_OrganizationId_Name"
                    UNIQUE ("OrganizationId", "Name")
            );
            CREATE UNIQUE INDEX IF NOT EXISTS "UX_organization_custom_roles_OrganizationId_Name_CI"
                ON organization_custom_roles ("OrganizationId", lower("Name"));
            ALTER TABLE organization_memberships
                ADD COLUMN IF NOT EXISTS "CustomRoleId" uuid NULL;
            DO $$
            BEGIN
                IF NOT EXISTS (
                    SELECT 1 FROM pg_constraint
                    WHERE conname = 'FK_organization_memberships_organization_custom_roles_CustomRoleId_OrganizationId'
                ) THEN
                    ALTER TABLE organization_memberships
                        ADD CONSTRAINT "FK_organization_memberships_organization_custom_roles_CustomRoleId_OrganizationId"
                        FOREIGN KEY ("CustomRoleId", "OrganizationId")
                        REFERENCES organization_custom_roles ("Id", "OrganizationId")
                        ON DELETE RESTRICT;
                END IF;
            END $$;

            ALTER TABLE service_requests
                ADD COLUMN IF NOT EXISTS "RequestType" character varying(60) NOT NULL DEFAULT 'Incident',
                ADD COLUMN IF NOT EXISTS "ClassificationMethod" character varying(40) NOT NULL DEFAULT 'Rules',
                ADD COLUMN IF NOT EXISTS "Source" integer NOT NULL DEFAULT 1,
                ADD COLUMN IF NOT EXISTS "Severity" integer NOT NULL DEFAULT 1,
                ADD COLUMN IF NOT EXISTS "DuplicateOfRequestId" uuid NULL,
                ADD COLUMN IF NOT EXISTS "FirstRespondedAt" timestamp with time zone NULL,
                ADD COLUMN IF NOT EXISTS "ResponseDueAt" timestamp with time zone NULL,
                ADD COLUMN IF NOT EXISTS "ResolutionDueAt" timestamp with time zone NULL,
                ADD COLUMN IF NOT EXISTS "ResolvedAt" timestamp with time zone NULL,
                ADD COLUMN IF NOT EXISTS "SlaPausedAt" timestamp with time zone NULL,
                ADD COLUMN IF NOT EXISTS "SlaPauseReason" character varying(500),
                ADD COLUMN IF NOT EXISTS "SlaPausedMinutes" integer NOT NULL DEFAULT 0,
                ADD COLUMN IF NOT EXISTS "EscalationLevel" integer NOT NULL DEFAULT 0,
                ADD COLUMN IF NOT EXISTS "CancellationReason" character varying(1000);

            DO $$
            BEGIN
                IF NOT EXISTS (
                    SELECT 1 FROM pg_constraint
                    WHERE conname = 'FK_service_requests_duplicate_request_same_organization'
                ) THEN
                    ALTER TABLE service_requests
                        ADD CONSTRAINT "FK_service_requests_duplicate_request_same_organization"
                        FOREIGN KEY ("DuplicateOfRequestId", "OrganizationId")
                        REFERENCES service_requests ("Id", "OrganizationId")
                        ON DELETE SET NULL ("DuplicateOfRequestId");
                END IF;
            END $$;

            CREATE TABLE IF NOT EXISTS service_request_comments (
                "Id" uuid NOT NULL PRIMARY KEY,
                "OrganizationId" uuid NOT NULL REFERENCES organizations ("Id") ON DELETE CASCADE,
                "ServiceRequestId" uuid NOT NULL,
                "AuthorUserId" uuid NULL,
                "AuthorName" character varying(200) NOT NULL,
                "AuthorRole" character varying(40) NOT NULL,
                "Body" character varying(4000) NOT NULL,
                "IsCustomerVisible" boolean NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL,
                CONSTRAINT "FK_service_request_comments_requests_same_organization"
                    FOREIGN KEY ("ServiceRequestId", "OrganizationId")
                    REFERENCES service_requests ("Id", "OrganizationId") ON DELETE CASCADE
            );
            CREATE INDEX IF NOT EXISTS "IX_service_request_comments_ServiceRequestId_CreatedAt"
                ON service_request_comments ("ServiceRequestId", "CreatedAt");

            CREATE TABLE IF NOT EXISTS service_request_attachments (
                "Id" uuid NOT NULL PRIMARY KEY,
                "OrganizationId" uuid NOT NULL REFERENCES organizations ("Id") ON DELETE CASCADE,
                "ServiceRequestId" uuid NOT NULL,
                "UploadedByUserId" uuid NULL,
                "FileName" character varying(255) NOT NULL,
                "ContentType" character varying(120) NOT NULL,
                "SizeBytes" bigint NOT NULL,
                "Content" bytea NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL,
                CONSTRAINT "FK_service_request_attachments_requests_same_organization"
                    FOREIGN KEY ("ServiceRequestId", "OrganizationId")
                    REFERENCES service_requests ("Id", "OrganizationId") ON DELETE CASCADE
            );
            CREATE INDEX IF NOT EXISTS "IX_service_request_attachments_ServiceRequestId_CreatedAt"
                ON service_request_attachments ("ServiceRequestId", "CreatedAt");

            CREATE TABLE IF NOT EXISTS service_request_sla_policies (
                "Id" uuid NOT NULL PRIMARY KEY,
                "OrganizationId" uuid NOT NULL REFERENCES organizations ("Id") ON DELETE CASCADE,
                "Priority" integer NOT NULL,
                "ResponseMinutes" integer NOT NULL,
                "ResolutionMinutes" integer NOT NULL,
                "EscalateAfterMinutes" integer NOT NULL,
                "UpdatedAt" timestamp with time zone NOT NULL,
                CONSTRAINT "AK_service_request_sla_policies_OrganizationId_Priority"
                    UNIQUE ("OrganizationId", "Priority")
            );

            CREATE TABLE IF NOT EXISTS service_request_sla_events (
                "Id" uuid NOT NULL PRIMARY KEY,
                "OrganizationId" uuid NOT NULL REFERENCES organizations ("Id") ON DELETE CASCADE,
                "ServiceRequestId" uuid NOT NULL,
                "Type" character varying(40) NOT NULL,
                "Details" character varying(1000) NOT NULL,
                "EscalationLevel" integer NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL,
                CONSTRAINT "FK_service_request_sla_events_requests_same_organization"
                    FOREIGN KEY ("ServiceRequestId", "OrganizationId")
                    REFERENCES service_requests ("Id", "OrganizationId") ON DELETE CASCADE
            );
            CREATE INDEX IF NOT EXISTS "IX_service_request_sla_events_ServiceRequestId_CreatedAt"
                ON service_request_sla_events ("ServiceRequestId", "CreatedAt");

            CREATE TABLE IF NOT EXISTS auth_action_tokens (
                "Id" uuid NOT NULL PRIMARY KEY,
                "UserId" uuid NOT NULL REFERENCES users ("Id") ON DELETE CASCADE,
                "OrganizationId" uuid NULL REFERENCES organizations ("Id") ON DELETE CASCADE,
                "Purpose" integer NOT NULL,
                "TokenHash" character varying(64) NOT NULL UNIQUE,
                "CreatedAt" timestamp with time zone NOT NULL,
                "ExpiresAt" timestamp with time zone NOT NULL,
                "UsedAt" timestamp with time zone NULL
            );
            CREATE INDEX IF NOT EXISTS "IX_auth_action_tokens_UserId_Purpose_ExpiresAt"
                ON auth_action_tokens ("UserId", "Purpose", "ExpiresAt");

            CREATE TABLE IF NOT EXISTS auth_sessions (
                "Id" uuid NOT NULL PRIMARY KEY,
                "UserId" uuid NOT NULL REFERENCES users ("Id") ON DELETE CASCADE,
                "OrganizationId" uuid NOT NULL REFERENCES organizations ("Id") ON DELETE CASCADE,
                "MembershipId" uuid NOT NULL REFERENCES organization_memberships ("Id") ON DELETE CASCADE,
                "UserAgent" character varying(500) NOT NULL,
                "IpAddress" character varying(80) NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL,
                "LastSeenAt" timestamp with time zone NOT NULL,
                "ExpiresAt" timestamp with time zone NOT NULL,
                "RevokedAt" timestamp with time zone NULL,
                "RevokeReason" character varying(100)
            );
            CREATE INDEX IF NOT EXISTS "IX_auth_sessions_UserId_RevokedAt_ExpiresAt"
                ON auth_sessions ("UserId", "RevokedAt", "ExpiresAt");

            CREATE TABLE IF NOT EXISTS auth_refresh_tokens (
                "Id" uuid NOT NULL PRIMARY KEY,
                "SessionId" uuid NOT NULL REFERENCES auth_sessions ("Id") ON DELETE CASCADE,
                "TokenHash" character varying(64) NOT NULL UNIQUE,
                "CreatedAt" timestamp with time zone NOT NULL,
                "ExpiresAt" timestamp with time zone NOT NULL,
                "UsedAt" timestamp with time zone NULL,
                "RevokedAt" timestamp with time zone NULL
            );
            CREATE INDEX IF NOT EXISTS "IX_auth_refresh_tokens_SessionId_ExpiresAt"
                ON auth_refresh_tokens ("SessionId", "ExpiresAt");

            CREATE TABLE IF NOT EXISTS login_security_events (
                "Id" uuid NOT NULL PRIMARY KEY,
                "UserId" uuid NULL,
                "OrganizationId" uuid NULL,
                "Email" character varying(320) NOT NULL,
                "IpAddress" character varying(80) NOT NULL,
                "UserAgent" character varying(500) NOT NULL,
                "Type" integer NOT NULL,
                "Details" character varying(1000) NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL
            );
            CREATE INDEX IF NOT EXISTS "IX_login_security_events_Email_CreatedAt"
                ON login_security_events ("Email", "CreatedAt");
            CREATE INDEX IF NOT EXISTS "IX_login_security_events_IpAddress_CreatedAt"
                ON login_security_events ("IpAddress", "CreatedAt");

            CREATE TABLE IF NOT EXISTS organization_role_permissions (
                "OrganizationId" uuid NOT NULL REFERENCES organizations ("Id") ON DELETE CASCADE,
                "Role" character varying(40) NOT NULL,
                "Permission" character varying(100) NOT NULL,
                "IsGranted" boolean NOT NULL,
                PRIMARY KEY ("OrganizationId", "Role", "Permission")
            );

            INSERT INTO service_request_sla_policies
                ("Id", "OrganizationId", "Priority", "ResponseMinutes",
                 "ResolutionMinutes", "EscalateAfterMinutes", "UpdatedAt")
            SELECT gen_random_uuid(), organization_row."Id", policy."Priority",
                policy."ResponseMinutes", policy."ResolutionMinutes",
                policy."EscalateAfterMinutes", NOW()
            FROM organizations organization_row
            CROSS JOIN (VALUES
                (0, 480, 2400, 1440),
                (1, 240, 1440, 720),
                (2, 60, 480, 240),
                (3, 15, 240, 60)
            ) AS policy("Priority", "ResponseMinutes", "ResolutionMinutes", "EscalateAfterMinutes")
            WHERE NOT EXISTS (
                SELECT 1 FROM service_request_sla_policies existing
                WHERE existing."OrganizationId" = organization_row."Id"
                    AND existing."Priority" = policy."Priority"
            );
            """,
            cancellationToken);
}
