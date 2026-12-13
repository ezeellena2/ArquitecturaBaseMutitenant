using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations;

/// <summary>
/// Instala las colas dedicadas del núcleo para lo que espera a un proveedor: <c>outbox</c> (el drenaje de correo y
/// WhatsApp, KAN-694) y <c>files</c> (el borrado de archivos liberados, KAN-698), fuera de <c>work</c> (ADR 0076 §4). La
/// migración es aditiva y prepara las tablas antes de que el primer publicador escriba en ellas (ADR 0060).
/// </summary>
public partial class ProviderWaitQueues : Migration
{
    private const string Schema = "messaging";

    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");

        migrationBuilder.CreateTable(
            name: "wolverine_queue_outbox",
            schema: Schema,
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                body = table.Column<byte[]>(type: "bytea", nullable: false),
                message_type = table.Column<string>(type: "varchar", nullable: false),
                keep_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                timestamp = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true, defaultValueSql: "now()"),
            },
            constraints: table => table.PrimaryKey("pkey_wolverine_queue_outbox_id", x => x.id));
        migrationBuilder.Sql("""CREATE INDEX idx_wolverine_queue_outbox_timestamp ON messaging.wolverine_queue_outbox USING btree (timestamp);""");

        migrationBuilder.CreateTable(
            name: "wolverine_queue_outbox_scheduled",
            schema: Schema,
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                body = table.Column<byte[]>(type: "bytea", nullable: false),
                message_type = table.Column<string>(type: "varchar", nullable: false),
                execution_time = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                keep_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                timestamp = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true, defaultValueSql: "now()"),
            },
            constraints: table => table.PrimaryKey("pkey_wolverine_queue_outbox_scheduled_id", x => x.id));
        migrationBuilder.Sql("""CREATE INDEX idx_wolverine_queue_outbox_scheduled_execution_time ON messaging.wolverine_queue_outbox_scheduled USING btree (execution_time);""");

        migrationBuilder.Sql("""GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE messaging.wolverine_queue_outbox, messaging.wolverine_queue_outbox_scheduled TO mt_app;""");

        migrationBuilder.CreateTable(
            name: "wolverine_queue_files",
            schema: Schema,
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                body = table.Column<byte[]>(type: "bytea", nullable: false),
                message_type = table.Column<string>(type: "varchar", nullable: false),
                keep_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                timestamp = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true, defaultValueSql: "now()"),
            },
            constraints: table => table.PrimaryKey("pkey_wolverine_queue_files_id", x => x.id));
        migrationBuilder.Sql("""CREATE INDEX idx_wolverine_queue_files_timestamp ON messaging.wolverine_queue_files USING btree (timestamp);""");

        migrationBuilder.CreateTable(
            name: "wolverine_queue_files_scheduled",
            schema: Schema,
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                body = table.Column<byte[]>(type: "bytea", nullable: false),
                message_type = table.Column<string>(type: "varchar", nullable: false),
                execution_time = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                keep_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                timestamp = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true, defaultValueSql: "now()"),
            },
            constraints: table => table.PrimaryKey("pkey_wolverine_queue_files_scheduled_id", x => x.id));
        migrationBuilder.Sql("""CREATE INDEX idx_wolverine_queue_files_scheduled_execution_time ON messaging.wolverine_queue_files_scheduled USING btree (execution_time);""");

        migrationBuilder.Sql("""GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE messaging.wolverine_queue_files, messaging.wolverine_queue_files_scheduled TO mt_app;""");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
        migrationBuilder.Sql("""LOCK TABLE messaging.wolverine_queue_outbox, messaging.wolverine_queue_outbox_scheduled, messaging.wolverine_queue_files, messaging.wolverine_queue_files_scheduled IN ACCESS EXCLUSIVE MODE;""");
        migrationBuilder.Sql("""DO $$ BEGIN IF EXISTS (SELECT 1 FROM messaging.wolverine_queue_outbox) OR EXISTS (SELECT 1 FROM messaging.wolverine_queue_outbox_scheduled) OR EXISTS (SELECT 1 FROM messaging.wolverine_queue_files) OR EXISTS (SELECT 1 FROM messaging.wolverine_queue_files_scheduled) THEN RAISE EXCEPTION 'Cannot drop the outbox or files queues while envelopes exist.'; END IF; END $$;""");

        migrationBuilder.DropTable(name: "wolverine_queue_files_scheduled", schema: Schema);
        migrationBuilder.DropTable(name: "wolverine_queue_files", schema: Schema);
        migrationBuilder.DropTable(name: "wolverine_queue_outbox_scheduled", schema: Schema);
        migrationBuilder.DropTable(name: "wolverine_queue_outbox", schema: Schema);
    }
}
