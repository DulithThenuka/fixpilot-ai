using Microsoft.EntityFrameworkCore;

namespace FixPilot.Infrastructure;

public static class ModuleTwoSchemaInitializer
{
    public static Task InitializeAsync(
        FixPilotDbContext db,
        CancellationToken cancellationToken = default) =>
        db.Database.ExecuteSqlRawAsync(
            """
            ALTER TABLE service_requests
                ADD COLUMN IF NOT EXISTS "ResolutionSummary" character varying(2000);

            CREATE TABLE IF NOT EXISTS request_activities (
                "Id" uuid NOT NULL PRIMARY KEY,
                "OrganizationId" uuid NOT NULL REFERENCES organizations ("Id") ON DELETE CASCADE,
                "ServiceRequestId" uuid NOT NULL REFERENCES service_requests ("Id") ON DELETE CASCADE,
                "ActorUserId" uuid NULL,
                "ActorName" character varying(200) NOT NULL,
                "ActorRole" character varying(40) NOT NULL,
                "Type" integer NOT NULL,
                "Message" character varying(2000) NOT NULL,
                "IsCustomerVisible" boolean NOT NULL,
                "MinutesWorked" integer NULL,
                "FromStatus" integer NULL,
                "ToStatus" integer NULL,
                "CreatedAt" timestamp with time zone NOT NULL
            );
            CREATE INDEX IF NOT EXISTS "IX_request_activities_ServiceRequestId_CreatedAt"
                ON request_activities ("ServiceRequestId", "CreatedAt");
            """,
            cancellationToken);
}
