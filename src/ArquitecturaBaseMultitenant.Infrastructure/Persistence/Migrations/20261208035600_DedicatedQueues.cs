using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// ADR 0076 §4 y §6 (B2, KAN-426 y KAN-427): agrega en <c>messaging</c> las tablas e índices de las colas dedicadas
    /// <c>assistant</c> y <c>forms</c> de <c>WolverineFx.Postgresql 6.65.1</c> y otorga permisos DML explícitos tabla por
    /// tabla a <c>mt_app</c>, sin abrir <c>pg_default_acl</c> ni mapear entidades en EF Core. No requiere excepción a
    /// ADR 0060: únicamente agrega objetos nuevos que la versión anterior no lee ni escribe. Al retirar cualquiera de los
    /// dos módulos, <c>DropAssistant</c> o <c>DropForms</c> borran también las dos tablas de su cola.
    /// </summary>
    public partial class DedicatedQueues : Migration
    {
        private const string Schema = "messaging";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");

            migrationBuilder.CreateTable(
                name: "wolverine_queue_assistant",
                schema: Schema,
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    body = table.Column<byte[]>(type: "bytea", nullable: false),
                    message_type = table.Column<string>(type: "varchar", nullable: false),
                    keep_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    timestamp = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true, defaultValueSql: "now()"),
                },
                constraints: table => table.PrimaryKey("pkey_wolverine_queue_assistant_id", x => x.id));
            migrationBuilder.Sql("""CREATE INDEX idx_wolverine_queue_assistant_timestamp ON messaging.wolverine_queue_assistant USING btree (timestamp);""");

            migrationBuilder.CreateTable(
                name: "wolverine_queue_assistant_scheduled",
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
                constraints: table => table.PrimaryKey("pkey_wolverine_queue_assistant_scheduled_id", x => x.id));
            migrationBuilder.Sql("""CREATE INDEX idx_wolverine_queue_assistant_scheduled_execution_time ON messaging.wolverine_queue_assistant_scheduled USING btree (execution_time);""");

            migrationBuilder.CreateTable(
                name: "wolverine_queue_forms",
                schema: Schema,
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    body = table.Column<byte[]>(type: "bytea", nullable: false),
                    message_type = table.Column<string>(type: "varchar", nullable: false),
                    keep_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    timestamp = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true, defaultValueSql: "now()"),
                },
                constraints: table => table.PrimaryKey("pkey_wolverine_queue_forms_id", x => x.id));
            migrationBuilder.Sql("""CREATE INDEX idx_wolverine_queue_forms_timestamp ON messaging.wolverine_queue_forms USING btree (timestamp);""");

            migrationBuilder.CreateTable(
                name: "wolverine_queue_forms_scheduled",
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
                constraints: table => table.PrimaryKey("pkey_wolverine_queue_forms_scheduled_id", x => x.id));
            migrationBuilder.Sql("""CREATE INDEX idx_wolverine_queue_forms_scheduled_execution_time ON messaging.wolverine_queue_forms_scheduled USING btree (execution_time);""");

            migrationBuilder.Sql("""GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE messaging.wolverine_queue_assistant, messaging.wolverine_queue_assistant_scheduled, messaging.wolverine_queue_forms, messaging.wolverine_queue_forms_scheduled TO mt_app;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.Sql("""LOCK TABLE messaging.wolverine_queue_assistant, messaging.wolverine_queue_assistant_scheduled, messaging.wolverine_queue_forms, messaging.wolverine_queue_forms_scheduled IN ACCESS EXCLUSIVE MODE;""");
            migrationBuilder.Sql("""DO $$ BEGIN IF EXISTS (SELECT 1 FROM messaging.wolverine_queue_assistant) OR EXISTS (SELECT 1 FROM messaging.wolverine_queue_assistant_scheduled) OR EXISTS (SELECT 1 FROM messaging.wolverine_queue_forms) OR EXISTS (SELECT 1 FROM messaging.wolverine_queue_forms_scheduled) THEN RAISE EXCEPTION 'Cannot drop dedicated messaging queues while envelopes exist.'; END IF; END $$;""");

            migrationBuilder.DropTable(name: "wolverine_queue_forms_scheduled", schema: Schema);
            migrationBuilder.DropTable(name: "wolverine_queue_forms", schema: Schema);
            migrationBuilder.DropTable(name: "wolverine_queue_assistant_scheduled", schema: Schema);
            migrationBuilder.DropTable(name: "wolverine_queue_assistant", schema: Schema);
        }
    }
}
