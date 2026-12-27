using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PlatformScheduledJobRuns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");

            migrationBuilder.CreateTable(
                name: "ScheduledJobRuns",
                schema: "platform",
                columns: table => new
                {
                    Number = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    JobId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    Origin = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    RequestedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    StartedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    FinishedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Outcome = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Reason = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    FailedScopes = table.Column<int>(type: "integer", nullable: true),
                    HasPendingWork = table.Column<bool>(type: "boolean", nullable: false),
                    Affected = table.Column<long>(type: "bigint", nullable: true),
                    SecurityEventId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ScheduledJobRuns", x => x.Number);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ScheduledJobRuns_FinishedAtUtc_Number",
                schema: "platform",
                table: "ScheduledJobRuns",
                columns: new[] { "FinishedAtUtc", "Number" },
                filter: " \"FinishedAtUtc\" IS NOT NULL ");

            migrationBuilder.CreateIndex(
                name: "IX_ScheduledJobRuns_JobId_StartedAtUtc_Number",
                schema: "platform",
                table: "ScheduledJobRuns",
                columns: new[] { "JobId", "StartedAtUtc", "Number" });

            migrationBuilder.CreateIndex(
                name: "IX_ScheduledJobRuns_StartedAtUtc_Number",
                schema: "platform",
                table: "ScheduledJobRuns",
                columns: new[] { "StartedAtUtc", "Number" },
                filter: " \"Outcome\" IN ('Failed', 'Partial', 'Running') OR \"Reason\" = 'KeyRingMismatch' ");

            migrationBuilder.Sql("""GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE platform."ScheduledJobRuns" TO mt_app;""");
            migrationBuilder.Sql("""GRANT USAGE ON SEQUENCE platform."ScheduledJobRuns_Number_seq" TO mt_app;""");

            // El mismo UPDATE evalúa los permisos vigentes y solo devuelve las cuentas que reciben el permiso por primera vez.
            migrationBuilder.Sql(
                """WITH changed AS ( """ +
                """UPDATE platform."PlatformPermissionAssignments" AS assignment """ +
                """SET "Permissions" = array_append("Permissions", 'platform.jobs.read') """ +
                """WHERE ('platform.audit.read' = ANY("Permissions") OR 'platform.operators.manage' = ANY("Permissions")) """ +
                """AND NOT ('platform.jobs.read' = ANY("Permissions")) """ +
                // El Down conserva la auditoría. Al volver a subir no se revierte una baja individual del permiso.
                """AND NOT EXISTS (SELECT FROM platform."SecurityEvents" ev WHERE ev."TargetAccountId" = assignment."UserId" """ +
                """AND ev."Type" = 'PlatformOperatorPermissionsChanged' AND ev."ActorKind" = 'System' """ +
                """AND ev."Reason" = 'Platform operator jobs permissions upgrade') """ +
                """RETURNING "UserId" """ +
                """) """ +
                """INSERT INTO platform."SecurityEvents" ("Id", "Type", "ActorKind", "ActorId", "TargetAccountId", "Reason", "OccurredAtUtc", "Changes") """ +
                """SELECT uuidv7(), 'PlatformOperatorPermissionsChanged', 'System', '00000000-0000-0000-0000-000000000000'::uuid, """ +
                """changed."UserId", 'Platform operator jobs permissions upgrade', CURRENT_TIMESTAMP, """ +
                """jsonb_build_object('platform.jobs.read', jsonb_build_object('before', false, 'after', true)) """ +
                """FROM changed;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            // La secuencia pertenece a la tabla. Los permisos, que pudieron cambiar a mano, y sus eventos se conservan.
            migrationBuilder.DropTable(
                name: "ScheduledJobRuns",
                schema: "platform");
        }
    }
}
