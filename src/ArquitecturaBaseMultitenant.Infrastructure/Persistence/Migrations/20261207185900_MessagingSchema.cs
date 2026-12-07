using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// ADR 0076 §2, §6 y §8 (B5, KAN-439): crea el esquema <c>messaging</c> de <c>mt_owner</c> con el DDL exacto de
    /// <c>WolverineFx.Postgresql 6.65.1</c> (almacenamiento de durabilidad, nodos y tablas de la cola <c>work</c>) y
    /// otorga permisos DML explícitos tabla por tabla y secuencia por secuencia a <c>mt_app</c>, sin abrir
    /// <c>pg_default_acl</c> ni mapear entidades en EF Core. No requiere excepción a ADR 0060: únicamente agrega un
    /// esquema y objetos nuevos que la versión anterior no lee ni escribe.
    /// </summary>
    public partial class MessagingSchema : Migration
    {
        private const string Schema = "messaging";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.Sql("""CREATE SCHEMA IF NOT EXISTS messaging; REVOKE ALL ON SCHEMA messaging FROM PUBLIC; GRANT USAGE ON SCHEMA messaging TO mt_app;""");

            migrationBuilder.CreateTable(
                name: "wolverine_outgoing_envelopes",
                schema: Schema,
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_id = table.Column<int>(type: "integer", nullable: false),
                    destination = table.Column<string>(type: "varchar", nullable: false),
                    deliver_by = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    body = table.Column<byte[]>(type: "bytea", nullable: false),
                    attempts = table.Column<int>(type: "integer", nullable: true, defaultValueSql: "0"),
                    message_type = table.Column<string>(type: "varchar", nullable: false),
                    timestamp = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true, defaultValueSql: "clock_timestamp()"),
                },
                constraints: table => table.PrimaryKey("pkey_wolverine_outgoing_envelopes_id", x => x.id));
            migrationBuilder.Sql("""CREATE INDEX idx_wolverine_outgoing_envelopes_owner ON messaging.wolverine_outgoing_envelopes USING btree (owner_id) WHERE (owner_id <> 0);""");
            migrationBuilder.Sql("""CREATE INDEX idx_wolverine_outgoing_envelopes_recover ON messaging.wolverine_outgoing_envelopes USING btree (destination) WHERE (owner_id = 0);""");

            migrationBuilder.CreateTable(
                name: "wolverine_incoming_envelopes",
                schema: Schema,
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "varchar", nullable: false),
                    owner_id = table.Column<int>(type: "integer", nullable: false),
                    execution_time = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    attempts = table.Column<int>(type: "integer", nullable: true, defaultValueSql: "0"),
                    body = table.Column<byte[]>(type: "bytea", nullable: false),
                    message_type = table.Column<string>(type: "varchar", nullable: false),
                    received_at = table.Column<string>(type: "varchar", nullable: true),
                    keep_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                },
                constraints: table => table.PrimaryKey("pkey_wolverine_incoming_envelopes_id", x => x.id));
            migrationBuilder.Sql("""CREATE INDEX idx_wolverine_incoming_envelopes_owner ON messaging.wolverine_incoming_envelopes USING btree (owner_id) WHERE (owner_id <> 0);""");
            migrationBuilder.Sql("""CREATE INDEX idx_wolverine_incoming_envelopes_recover ON messaging.wolverine_incoming_envelopes USING btree (received_at) WHERE (status = 'Incoming' AND owner_id = 0);""");
            migrationBuilder.Sql("""CREATE INDEX idx_wolverine_incoming_envelopes_keep_until ON messaging.wolverine_incoming_envelopes USING btree (keep_until) WHERE (status = 'Handled');""");
            migrationBuilder.Sql("""CREATE INDEX idx_wolverine_incoming_envelopes_scheduled ON messaging.wolverine_incoming_envelopes USING btree (execution_time) WHERE (status = 'Scheduled');""");

            migrationBuilder.CreateTable(
                name: "wolverine_dead_letters",
                schema: Schema,
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    execution_time = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    body = table.Column<byte[]>(type: "bytea", nullable: false),
                    message_type = table.Column<string>(type: "varchar", nullable: false),
                    received_at = table.Column<string>(type: "varchar", nullable: true),
                    source = table.Column<string>(type: "varchar", nullable: true),
                    exception_type = table.Column<string>(type: "varchar", nullable: true),
                    exception_message = table.Column<string>(type: "varchar", nullable: true),
                    sent_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    replayable = table.Column<bool>(type: "boolean", nullable: true),
                    failure_group = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: true),
                    failure_title = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true),
                    failed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    first_failed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    replay_count = table.Column<int>(type: "integer", nullable: true),
                    last_replayed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    archived_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    // DeadLetterQueueExpirationEnabled (QueuesRegistration): el vencimiento de cada sobre muerto.
                    expires = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                },
                constraints: table => table.PrimaryKey("pkey_wolverine_dead_letters_id", x => x.id));
            migrationBuilder.Sql("""CREATE INDEX idx_wolverine_dead_letters_replayable ON messaging.wolverine_dead_letters USING btree (replayable) WHERE (replayable = true);""");
            migrationBuilder.Sql("""CREATE INDEX idx_wolverine_dead_letters_failure_group ON messaging.wolverine_dead_letters USING btree (failure_group);""");
            migrationBuilder.Sql("""CREATE INDEX idx_wolverine_dead_letters_expires ON messaging.wolverine_dead_letters USING btree (expires) WHERE (expires IS NOT NULL);""");

            migrationBuilder.CreateTable(
                name: "wolverine_dead_letter_history",
                schema: Schema,
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    replay_count = table.Column<int>(type: "integer", nullable: true),
                    last_replayed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    first_failed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                },
                constraints: table => table.PrimaryKey("pkey_wolverine_dead_letter_history_id", x => x.id));
            migrationBuilder.Sql("""CREATE INDEX idx_wolverine_dead_letter_history_last_replayed_at ON messaging.wolverine_dead_letter_history USING btree (last_replayed_at);""");

            migrationBuilder.CreateTable(
                name: "wolverine_nodes",
                schema: Schema,
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    node_number = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.SerialColumn),
                    description = table.Column<string>(type: "varchar", nullable: false),
                    uri = table.Column<string>(type: "varchar", nullable: false),
                    started = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    health_check = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    version = table.Column<string>(type: "varchar", nullable: true),
                    capabilities = table.Column<string[]>(type: "text[]", nullable: true),
                },
                constraints: table => table.PrimaryKey("pkey_wolverine_nodes_id", x => x.id));

            migrationBuilder.CreateTable(
                name: "wolverine_node_assignments",
                schema: Schema,
                columns: table => new
                {
                    id = table.Column<string>(type: "varchar", nullable: false),
                    node_id = table.Column<Guid>(type: "uuid", nullable: true),
                    started = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                },
                constraints: table =>
                {
                    table.PrimaryKey("pkey_wolverine_node_assignments_id", x => x.id);
                    table.ForeignKey(
                        name: "fkey_wolverine_node_assignments_node_id",
                        column: x => x.node_id,
                        principalSchema: Schema,
                        principalTable: "wolverine_nodes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "wolverine_control_queue",
                schema: Schema,
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    message_type = table.Column<string>(type: "varchar", nullable: false),
                    node_id = table.Column<Guid>(type: "uuid", nullable: false),
                    body = table.Column<byte[]>(type: "bytea", nullable: false),
                    posted = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "NOW()"),
                    expires = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                },
                constraints: table => table.PrimaryKey("pkey_wolverine_control_queue_id", x => x.id));

            migrationBuilder.CreateTable(
                name: "wolverine_node_records",
                schema: Schema,
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.SerialColumn),
                    node_number = table.Column<int>(type: "integer", nullable: false),
                    event_name = table.Column<string>(type: "varchar", nullable: false),
                    timestamp = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    description = table.Column<string>(type: "varchar", nullable: true),
                },
                constraints: table => table.PrimaryKey("pkey_wolverine_node_records_id", x => x.id));

            migrationBuilder.CreateTable(
                name: "wolverine_agent_restrictions",
                schema: Schema,
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    uri = table.Column<string>(type: "varchar", nullable: false),
                    type = table.Column<string>(type: "varchar", nullable: false),
                    node = table.Column<int>(type: "integer", nullable: false, defaultValueSql: "0"),
                },
                constraints: table => table.PrimaryKey("pkey_wolverine_agent_restrictions_id", x => x.id));

            migrationBuilder.CreateTable(
                name: "wolverine_queue_work",
                schema: Schema,
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    body = table.Column<byte[]>(type: "bytea", nullable: false),
                    message_type = table.Column<string>(type: "varchar", nullable: false),
                    keep_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    timestamp = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true, defaultValueSql: "now()"),
                },
                constraints: table => table.PrimaryKey("pkey_wolverine_queue_work_id", x => x.id));
            migrationBuilder.Sql("""CREATE INDEX idx_wolverine_queue_work_timestamp ON messaging.wolverine_queue_work USING btree (timestamp);""");

            migrationBuilder.CreateTable(
                name: "wolverine_queue_work_scheduled",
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
                constraints: table => table.PrimaryKey("pkey_wolverine_queue_work_scheduled_id", x => x.id));
            migrationBuilder.Sql("""CREATE INDEX idx_wolverine_queue_work_scheduled_execution_time ON messaging.wolverine_queue_work_scheduled USING btree (execution_time);""");

            migrationBuilder.Sql("""GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE messaging.wolverine_outgoing_envelopes, messaging.wolverine_incoming_envelopes, messaging.wolverine_dead_letters, messaging.wolverine_dead_letter_history, messaging.wolverine_nodes, messaging.wolverine_node_assignments, messaging.wolverine_control_queue, messaging.wolverine_node_records, messaging.wolverine_agent_restrictions, messaging.wolverine_queue_work, messaging.wolverine_queue_work_scheduled TO mt_app;""");
            migrationBuilder.Sql("""GRANT USAGE, SELECT, UPDATE ON SEQUENCE messaging.wolverine_nodes_node_number_seq, messaging.wolverine_node_records_id_seq TO mt_app;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.Sql("""LOCK TABLE messaging.wolverine_outgoing_envelopes, messaging.wolverine_incoming_envelopes, messaging.wolverine_dead_letters, messaging.wolverine_queue_work, messaging.wolverine_queue_work_scheduled IN ACCESS EXCLUSIVE MODE;""");
            migrationBuilder.Sql("""DO $$ BEGIN IF EXISTS (SELECT 1 FROM messaging.wolverine_outgoing_envelopes) OR EXISTS (SELECT 1 FROM messaging.wolverine_incoming_envelopes) OR EXISTS (SELECT 1 FROM messaging.wolverine_dead_letters) OR EXISTS (SELECT 1 FROM messaging.wolverine_queue_work) OR EXISTS (SELECT 1 FROM messaging.wolverine_queue_work_scheduled) THEN RAISE EXCEPTION 'Cannot drop messaging schema while envelopes exist.'; END IF; END $$;""");

            migrationBuilder.DropTable(name: "wolverine_queue_work_scheduled", schema: Schema);
            migrationBuilder.DropTable(name: "wolverine_queue_work", schema: Schema);
            migrationBuilder.DropTable(name: "wolverine_agent_restrictions", schema: Schema);
            migrationBuilder.DropTable(name: "wolverine_node_records", schema: Schema);
            migrationBuilder.DropTable(name: "wolverine_control_queue", schema: Schema);
            migrationBuilder.DropTable(name: "wolverine_node_assignments", schema: Schema);
            migrationBuilder.DropTable(name: "wolverine_nodes", schema: Schema);
            migrationBuilder.DropTable(name: "wolverine_dead_letter_history", schema: Schema);
            migrationBuilder.DropTable(name: "wolverine_dead_letters", schema: Schema);
            migrationBuilder.DropTable(name: "wolverine_incoming_envelopes", schema: Schema);
            migrationBuilder.DropTable(name: "wolverine_outgoing_envelopes", schema: Schema);

            migrationBuilder.Sql("""DROP SCHEMA IF EXISTS messaging;""");
        }
    }
}
