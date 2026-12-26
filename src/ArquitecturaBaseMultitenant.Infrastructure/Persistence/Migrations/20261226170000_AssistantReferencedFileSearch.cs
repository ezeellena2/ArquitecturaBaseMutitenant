using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// De las claves que le pasan, cuáles tienen un adjunto del Asistente en cualquier organización o en Plataforma: una sola consulta en vez
    /// de una por organización. Devuelve solo esas mismas claves, nunca de quién son. Puramente aditiva.
    /// </summary>
    public partial class AssistantReferencedFileSearch : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("""
                CREATE FUNCTION tenant.list_referenced_assistant_files(keys text[]) RETURNS SETOF text
                LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog AS $function$
                    SELECT file."StorageKey"::text FROM tenant."AssistantAttachments" file WHERE file."StorageKey" = ANY(keys)
                    UNION SELECT file."StorageKey"::text FROM platform."PlatformAssistantAttachments" file WHERE file."StorageKey" = ANY(keys)
                $function$;
                """);
            migrationBuilder.Sql("REVOKE ALL ON FUNCTION tenant.list_referenced_assistant_files(text[]) FROM PUBLIC;");
            migrationBuilder.Sql("GRANT EXECUTE ON FUNCTION tenant.list_referenced_assistant_files(text[]) TO mt_app;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("DROP FUNCTION tenant.list_referenced_assistant_files(text[]);");
        }
    }
}
