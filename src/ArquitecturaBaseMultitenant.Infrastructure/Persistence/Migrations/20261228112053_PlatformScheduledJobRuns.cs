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

            // Un evento publicado sin efecto no admite un índice parcial entre tablas. Guardamos solo su clave.
            // No se modifica el evento al tomarlo: el receptor usa su xmin como control de concurrencia.
            migrationBuilder.Sql("CREATE TABLE dispatch.unclaimed_events ( " +
                "    origin text NOT NULL, effect_key uuid NOT NULL, revision integer NOT NULL, " +
                "    PRIMARY KEY (origin,effect_key,revision), " +
                "    FOREIGN KEY (origin,effect_key,revision) " +
                "        REFERENCES dispatch.dispatch_events(origin,effect_key,revision) ON DELETE CASCADE " +
                "); " +
                "REVOKE ALL ON dispatch.unclaimed_events FROM PUBLIC, mt_app; " +
                "CREATE FUNCTION dispatch.track_unclaimed() RETURNS trigger " +
                "LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$ " +
                "BEGIN " +
                "    IF TG_TABLE_NAME='dispatch_effects' THEN " +
                "        DELETE FROM dispatch.unclaimed_events " +
                "        WHERE (origin,effect_key,revision)=(NEW.origin,NEW.effect_key,NEW.revision); " +
                "    ELSE " +
                "        INSERT INTO dispatch.unclaimed_events (origin,effect_key,revision) " +
                "        SELECT NEW.origin,NEW.effect_key,NEW.revision " +
                "        WHERE NOT EXISTS ( " +
                "            SELECT FROM dispatch.dispatch_effects " +
                "            WHERE (origin,effect_key,revision)=(NEW.origin,NEW.effect_key,NEW.revision) " +
                "        ) ON CONFLICT DO NOTHING; " +
                "    END IF; " +
                "    RETURN NULL; " +
                "END $$; " +
                "REVOKE ALL ON FUNCTION dispatch.track_unclaimed() FROM PUBLIC, mt_app; " +
                "CREATE TRIGGER dispatch_published AFTER INSERT OR UPDATE OF published_at " +
                "    ON dispatch.dispatch_events FOR EACH ROW WHEN (NEW.published_at IS NOT NULL) " +
                "    EXECUTE FUNCTION dispatch.track_unclaimed(); " +
                "CREATE TRIGGER dispatch_claimed AFTER INSERT ON dispatch.dispatch_effects " +
                "    FOR EACH ROW EXECUTE FUNCTION dispatch.track_unclaimed(); ");

            // El índice concurrente de B5 debe reconocer también las difusiones del histórico.
            // ix_dispatch_work_signal solo usa los dos contratos anteriores, cuyos valores se conservan.
            migrationBuilder.Sql("CREATE OR REPLACE FUNCTION dispatch.work_id(identity_name text, body bytea) RETURNS uuid " +
                "LANGUAGE plpgsql IMMUTABLE STRICT SET search_path = pg_catalog, pg_temp AS $$ " +
                "BEGIN " +
                "RETURN (convert_from(body, 'UTF8')::jsonb ->> CASE identity_name " +
                "WHEN 'assistant.execute-turn' THEN 'TurnId' " +
                "WHEN 'forms.execute-publication' THEN 'PublicationId' " +
                "WHEN 'whatsapp.trigger-broadcast' THEN 'BroadcastId' " +
                "END)::uuid; " +
                "EXCEPTION WHEN data_exception THEN " +
                "RETURN NULL; " +
                "END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.Sql("DROP TRIGGER dispatch_claimed ON dispatch.dispatch_effects; " +
                "DROP TRIGGER dispatch_published ON dispatch.dispatch_events; " +
                "DROP FUNCTION dispatch.track_unclaimed(); " +
                "DROP TABLE dispatch.unclaimed_events; ");
            // La secuencia pertenece a la tabla. Los permisos, que pudieron cambiar a mano, y sus eventos se conservan.
            migrationBuilder.DropTable(
                name: "ScheduledJobRuns",
                schema: "platform");

            // Recuperar la función de DispatchWorkIdentity sin tocar las entregas ni los cuerpos.
            migrationBuilder.Sql("CREATE OR REPLACE FUNCTION dispatch.work_id(identity_name text, body bytea) RETURNS uuid " +
                "LANGUAGE plpgsql IMMUTABLE STRICT SET search_path = pg_catalog, pg_temp AS $$ " +
                "BEGIN " +
                "RETURN (convert_from(body, 'UTF8')::jsonb ->> CASE identity_name " +
                "WHEN 'assistant.execute-turn' THEN 'TurnId' " +
                "WHEN 'forms.execute-publication' THEN 'PublicationId' " +
                "END)::uuid; " +
                "EXCEPTION WHEN data_exception THEN " +
                "RETURN NULL; " +
                "END $$;");
        }
    }
}
