using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DispatchWorkIdentity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            // El identificador de estos dos contratos de Plataforma está en el cuerpo, no en tenant_id.
            // Indexar también las entregas de la versión anterior, sin reescribirlas. El cuerpo siempre es UTF-8.
            migrationBuilder.Sql("CREATE FUNCTION dispatch.work_id(identity_name text, body bytea) RETURNS uuid " +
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

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.Sql("""DROP FUNCTION dispatch.work_id(text, bytea);""");
        }
    }
}
