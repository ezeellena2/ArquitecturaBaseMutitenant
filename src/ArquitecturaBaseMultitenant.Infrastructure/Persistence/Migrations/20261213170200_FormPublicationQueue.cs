using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations;

/// <summary>
/// Instala la cola dedicada de las publicaciones de formularios (<c>formpublications</c>, KAN-699): una publicación puede tardar
/// hasta 30 minutos con Meta lento y ya no frena las acciones y los documentos que siguen en <c>forms</c>. La migración es aditiva y
/// prepara las tablas antes de que el primer publicador escriba en ellas (ADR 0060).
/// </summary>
public partial class FormPublicationQueue : Migration
{
    private const string Schema = "messaging";

    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");

        migrationBuilder.CreateTable(
            name: "wolverine_queue_formpublications",
            schema: Schema,
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                body = table.Column<byte[]>(type: "bytea", nullable: false),
                message_type = table.Column<string>(type: "varchar", nullable: false),
                keep_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                timestamp = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true, defaultValueSql: "now()"),
            },
            constraints: table => table.PrimaryKey("pkey_wolverine_queue_formpublications_id", x => x.id));
        migrationBuilder.Sql("""CREATE INDEX idx_wolverine_queue_formpublications_timestamp ON messaging.wolverine_queue_formpublications USING btree (timestamp);""");

        migrationBuilder.CreateTable(
            name: "wolverine_queue_formpublications_scheduled",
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
            constraints: table => table.PrimaryKey("pkey_wolverine_queue_formpublications_scheduled_id", x => x.id));
        migrationBuilder.Sql("""CREATE INDEX idx_wolverine_queue_formpublications_scheduled_execution_time ON messaging.wolverine_queue_formpublications_scheduled USING btree (execution_time);""");

        migrationBuilder.Sql("""GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE messaging.wolverine_queue_formpublications, messaging.wolverine_queue_formpublications_scheduled TO mt_app;""");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
        migrationBuilder.Sql("""LOCK TABLE messaging.wolverine_queue_formpublications, messaging.wolverine_queue_formpublications_scheduled IN ACCESS EXCLUSIVE MODE;""");
        migrationBuilder.Sql("""DO $$ BEGIN IF EXISTS (SELECT 1 FROM messaging.wolverine_queue_formpublications) OR EXISTS (SELECT 1 FROM messaging.wolverine_queue_formpublications_scheduled) THEN RAISE EXCEPTION 'Cannot drop the form publication queue while envelopes exist.'; END IF; END $$;""");

        migrationBuilder.DropTable(name: "wolverine_queue_formpublications_scheduled", schema: Schema);
        migrationBuilder.DropTable(name: "wolverine_queue_formpublications", schema: Schema);
    }
}
