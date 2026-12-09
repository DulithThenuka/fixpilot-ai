using Microsoft.EntityFrameworkCore;

namespace FixPilot.Infrastructure;

public static class ModuleThreeSchemaInitializer
{
    public static Task InitializeAsync(
        FixPilotDbContext db,
        CancellationToken cancellationToken = default) =>
        db.Database.ExecuteSqlRawAsync(
            """
            ALTER TABLE customers
                ADD COLUMN IF NOT EXISTS "Reference" character varying(50),
                ADD COLUMN IF NOT EXISTS "Type" integer NOT NULL DEFAULT 1,
                ADD COLUMN IF NOT EXISTS "BillingAddress" character varying(500),
                ADD COLUMN IF NOT EXISTS "Industry" character varying(100),
                ADD COLUMN IF NOT EXISTS "Status" integer NOT NULL DEFAULT 0,
                ADD COLUMN IF NOT EXISTS "PreferredLanguage" character varying(80),
                ADD COLUMN IF NOT EXISTS "PreferredCommunicationMethod" character varying(40),
                ADD COLUMN IF NOT EXISTS "AccountManagerUserId" uuid;

            ALTER TABLE customers ALTER COLUMN "Email" DROP NOT NULL;
            ALTER TABLE customers ALTER COLUMN "Phone" DROP NOT NULL;
            ALTER TABLE service_requests
                ADD COLUMN IF NOT EXISTS "CustomerSiteId" uuid;
            UPDATE customers
                SET "Reference" = 'CUS-' || UPPER(LEFT(REPLACE("Id"::text, '-', ''), 12))
                WHERE "Reference" IS NULL OR "Reference" = '';
            ALTER TABLE customers ALTER COLUMN "Reference" SET NOT NULL;

            CREATE UNIQUE INDEX IF NOT EXISTS "IX_customers_OrganizationId_Reference"
                ON customers ("OrganizationId", "Reference");
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_customers_Id_OrganizationId"
                ON customers ("Id", "OrganizationId");
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_users_Id_OrganizationId"
                ON users ("Id", "OrganizationId");
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_service_requests_Id_OrganizationId"
                ON service_requests ("Id", "OrganizationId");
            CREATE INDEX IF NOT EXISTS "IX_customers_OrganizationId_Email"
                ON customers ("OrganizationId", "Email");

            DO $$
            BEGIN
                IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'FK_service_requests_customers_CustomerId_OrganizationId') THEN
                    ALTER TABLE service_requests
                        ADD CONSTRAINT "FK_service_requests_customers_CustomerId_OrganizationId"
                        FOREIGN KEY ("CustomerId", "OrganizationId")
                        REFERENCES customers ("Id", "OrganizationId") ON DELETE RESTRICT;
                END IF;
            END $$;

            CREATE TABLE IF NOT EXISTS customer_contacts (
                "Id" uuid NOT NULL PRIMARY KEY,
                "OrganizationId" uuid NOT NULL REFERENCES organizations ("Id") ON DELETE CASCADE,
                "CustomerId" uuid NOT NULL,
                "FirstName" character varying(100) NOT NULL,
                "LastName" character varying(100) NOT NULL,
                "JobTitle" character varying(100),
                "Department" character varying(100),
                "Email" character varying(320),
                "Phone" character varying(50),
                "AlternativePhone" character varying(50),
                "Role" character varying(40) NOT NULL,
                "PreferredCommunicationMethod" character varying(40) NOT NULL,
                "IsPrimary" boolean NOT NULL,
                "IsActive" boolean NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL,
                CONSTRAINT "FK_customer_contacts_customers_CustomerId_OrganizationId"
                    FOREIGN KEY ("CustomerId", "OrganizationId")
                    REFERENCES customers ("Id", "OrganizationId") ON DELETE CASCADE
            );
            CREATE INDEX IF NOT EXISTS "IX_customer_contacts_CustomerId_IsActive"
                ON customer_contacts ("CustomerId", "IsActive");

            CREATE TABLE IF NOT EXISTS customer_sites (
                "Id" uuid NOT NULL PRIMARY KEY,
                "OrganizationId" uuid NOT NULL REFERENCES organizations ("Id") ON DELETE CASCADE,
                "CustomerId" uuid NOT NULL,
                "Name" character varying(150) NOT NULL,
                "Code" character varying(50),
                "Address" character varying(500) NOT NULL,
                "City" character varying(100) NOT NULL,
                "Country" character varying(100) NOT NULL,
                "ContactPerson" character varying(200),
                "ContactNumber" character varying(50),
                "Latitude" numeric,
                "Longitude" numeric,
                "OperatingHours" character varying(300),
                "AccessInstructions" character varying(1000),
                "SpecialRequirements" character varying(1000),
                "IsActive" boolean NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL,
                CONSTRAINT "FK_customer_sites_customers_CustomerId_OrganizationId"
                    FOREIGN KEY ("CustomerId", "OrganizationId")
                    REFERENCES customers ("Id", "OrganizationId") ON DELETE CASCADE
            );
            CREATE INDEX IF NOT EXISTS "IX_customer_sites_CustomerId_IsActive"
                ON customer_sites ("CustomerId", "IsActive");
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_customer_sites_Id_CustomerId_OrganizationId"
                ON customer_sites ("Id", "CustomerId", "OrganizationId");
            DO $$
            BEGIN
                IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'FK_service_requests_customer_sites_CustomerSiteId_CustomerId_OrganizationId') THEN
                    ALTER TABLE service_requests
                        ADD CONSTRAINT "FK_service_requests_customer_sites_CustomerSiteId_CustomerId_OrganizationId"
                        FOREIGN KEY ("CustomerSiteId", "CustomerId", "OrganizationId")
                        REFERENCES customer_sites ("Id", "CustomerId", "OrganizationId") ON DELETE RESTRICT;
                END IF;
            END $$;

            CREATE TABLE IF NOT EXISTS customer_notes (
                "Id" uuid NOT NULL PRIMARY KEY,
                "OrganizationId" uuid NOT NULL REFERENCES organizations ("Id") ON DELETE CASCADE,
                "CustomerId" uuid NOT NULL,
                "ContactId" uuid,
                "SiteId" uuid,
                "CreatedByUserId" uuid,
                "Body" character varying(4000) NOT NULL,
                "Visibility" integer NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL,
                CONSTRAINT "FK_customer_notes_customers_CustomerId_OrganizationId"
                    FOREIGN KEY ("CustomerId", "OrganizationId")
                    REFERENCES customers ("Id", "OrganizationId") ON DELETE CASCADE
            );
            CREATE INDEX IF NOT EXISTS "IX_customer_notes_CustomerId_CreatedAt"
                ON customer_notes ("CustomerId", "CreatedAt");

            CREATE TABLE IF NOT EXISTS customer_interactions (
                "Id" uuid NOT NULL PRIMARY KEY,
                "OrganizationId" uuid NOT NULL REFERENCES organizations ("Id") ON DELETE CASCADE,
                "CustomerId" uuid NOT NULL,
                "ContactId" uuid,
                "ServiceRequestId" uuid,
                "CreatedByUserId" uuid,
                "Channel" character varying(30) NOT NULL,
                "Subject" character varying(200) NOT NULL,
                "Summary" character varying(4000) NOT NULL,
                "Outcome" character varying(1000),
                "OccurredAt" timestamp with time zone NOT NULL,
                "FollowUpAt" timestamp with time zone,
                "CreatedAt" timestamp with time zone NOT NULL,
                CONSTRAINT "FK_customer_interactions_customers_CustomerId_OrganizationId"
                    FOREIGN KEY ("CustomerId", "OrganizationId")
                    REFERENCES customers ("Id", "OrganizationId") ON DELETE CASCADE
            );
            CREATE INDEX IF NOT EXISTS "IX_customer_interactions_CustomerId_OccurredAt"
                ON customer_interactions ("CustomerId", "OccurredAt");

            CREATE TABLE IF NOT EXISTS customer_complaints (
                "Id" uuid NOT NULL PRIMARY KEY,
                "OrganizationId" uuid NOT NULL REFERENCES organizations ("Id") ON DELETE CASCADE,
                "CustomerId" uuid NOT NULL,
                "ServiceRequestId" uuid,
                "AssignedUserId" uuid,
                "Reference" character varying(50) NOT NULL,
                "Category" character varying(50) NOT NULL,
                "Description" character varying(4000) NOT NULL,
                "Priority" integer NOT NULL,
                "Status" integer NOT NULL,
                "Resolution" character varying(4000),
                "CreatedAt" timestamp with time zone NOT NULL,
                "UpdatedAt" timestamp with time zone NOT NULL,
                CONSTRAINT "FK_customer_complaints_customers_CustomerId_OrganizationId"
                    FOREIGN KEY ("CustomerId", "OrganizationId")
                    REFERENCES customers ("Id", "OrganizationId") ON DELETE CASCADE
            );
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_customer_complaints_OrganizationId_Reference"
                ON customer_complaints ("OrganizationId", "Reference");
            CREATE INDEX IF NOT EXISTS "IX_customer_complaints_CustomerId_CreatedAt"
                ON customer_complaints ("CustomerId", "CreatedAt");

            CREATE UNIQUE INDEX IF NOT EXISTS "IX_customer_complaints_Id_OrganizationId"
                ON customer_complaints ("Id", "OrganizationId");
            CREATE TABLE IF NOT EXISTS customer_complaint_history (
                "Id" uuid NOT NULL PRIMARY KEY,
                "OrganizationId" uuid NOT NULL REFERENCES organizations ("Id") ON DELETE CASCADE,
                "ComplaintId" uuid NOT NULL,
                "ActorUserId" uuid,
                "FromStatus" integer NOT NULL,
                "ToStatus" integer NOT NULL,
                "Note" character varying(2000) NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL,
                CONSTRAINT "FK_customer_complaint_history_customer_complaints_ComplaintId_OrganizationId"
                    FOREIGN KEY ("ComplaintId", "OrganizationId")
                    REFERENCES customer_complaints ("Id", "OrganizationId") ON DELETE CASCADE
            );
            CREATE INDEX IF NOT EXISTS "IX_customer_complaint_history_ComplaintId_CreatedAt"
                ON customer_complaint_history ("ComplaintId", "CreatedAt");

            CREATE TABLE IF NOT EXISTS customer_feedback (
                "Id" uuid NOT NULL PRIMARY KEY,
                "OrganizationId" uuid NOT NULL REFERENCES organizations ("Id") ON DELETE CASCADE,
                "CustomerId" uuid NOT NULL,
                "ServiceRequestId" uuid NOT NULL,
                "ContactId" uuid,
                "CreatedByUserId" uuid,
                "Rating" integer NOT NULL,
                "NetPromoterScore" integer,
                "Comment" character varying(2000),
                "CreatedAt" timestamp with time zone NOT NULL,
                CONSTRAINT "FK_customer_feedback_customers_CustomerId_OrganizationId"
                    FOREIGN KEY ("CustomerId", "OrganizationId")
                    REFERENCES customers ("Id", "OrganizationId") ON DELETE CASCADE,
                CONSTRAINT "FK_customer_feedback_service_requests_ServiceRequestId_OrganizationId"
                    FOREIGN KEY ("ServiceRequestId", "OrganizationId")
                    REFERENCES service_requests ("Id", "OrganizationId") ON DELETE CASCADE
            );
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_customer_feedback_OrganizationId_ServiceRequestId"
                ON customer_feedback ("OrganizationId", "ServiceRequestId");
            CREATE INDEX IF NOT EXISTS "IX_customer_feedback_CustomerId_CreatedAt"
                ON customer_feedback ("CustomerId", "CreatedAt");

            CREATE TABLE IF NOT EXISTS customer_tags (
                "Id" uuid NOT NULL PRIMARY KEY,
                "OrganizationId" uuid NOT NULL REFERENCES organizations ("Id") ON DELETE CASCADE,
                "Name" character varying(50) NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL,
                CONSTRAINT "AK_customer_tags_Id_OrganizationId" UNIQUE ("Id", "OrganizationId")
            );
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_customer_tags_OrganizationId_Name"
                ON customer_tags ("OrganizationId", "Name");

            CREATE TABLE IF NOT EXISTS customer_tag_assignments (
                "OrganizationId" uuid NOT NULL REFERENCES organizations ("Id") ON DELETE CASCADE,
                "CustomerId" uuid NOT NULL,
                "TagId" uuid NOT NULL,
                CONSTRAINT "PK_customer_tag_assignments" PRIMARY KEY ("CustomerId", "TagId"),
                CONSTRAINT "FK_customer_tag_assignments_customers_CustomerId_OrganizationId"
                    FOREIGN KEY ("CustomerId", "OrganizationId")
                    REFERENCES customers ("Id", "OrganizationId") ON DELETE CASCADE,
                CONSTRAINT "FK_customer_tag_assignments_customer_tags_TagId_OrganizationId"
                    FOREIGN KEY ("TagId", "OrganizationId")
                    REFERENCES customer_tags ("Id", "OrganizationId") ON DELETE CASCADE
            );

            CREATE TABLE IF NOT EXISTS customer_portal_memberships (
                "Id" uuid NOT NULL PRIMARY KEY,
                "OrganizationId" uuid NOT NULL REFERENCES organizations ("Id") ON DELETE CASCADE,
                "CustomerId" uuid NOT NULL,
                "UserId" uuid NOT NULL,
                "ContactId" uuid,
                "CreatedAt" timestamp with time zone NOT NULL,
                CONSTRAINT "FK_customer_portal_memberships_customers_CustomerId_OrganizationId"
                    FOREIGN KEY ("CustomerId", "OrganizationId")
                    REFERENCES customers ("Id", "OrganizationId") ON DELETE CASCADE,
                CONSTRAINT "FK_customer_portal_memberships_users_UserId_OrganizationId"
                    FOREIGN KEY ("UserId", "OrganizationId")
                    REFERENCES users ("Id", "OrganizationId") ON DELETE CASCADE
            );
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_customer_portal_memberships_UserId_OrganizationId"
                ON customer_portal_memberships ("UserId", "OrganizationId");

            CREATE TABLE IF NOT EXISTS customer_import_jobs (
                "Id" uuid NOT NULL PRIMARY KEY,
                "OrganizationId" uuid NOT NULL REFERENCES organizations ("Id") ON DELETE CASCADE,
                "CreatedByUserId" uuid,
                "FileName" character varying(255) NOT NULL,
                "RowCount" integer NOT NULL,
                "ImportedCount" integer NOT NULL,
                "RejectedCount" integer NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL
            );
            CREATE INDEX IF NOT EXISTS "IX_customer_import_jobs_OrganizationId_CreatedAt"
                ON customer_import_jobs ("OrganizationId", "CreatedAt");
            """,
            cancellationToken);
}
