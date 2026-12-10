using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class StoredFileCleanupDiscovery : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("""CREATE POLICY stored_file_cleanup_discovery ON tenant."StoredFiles" FOR SELECT TO mt_owner USING ("ReleasedAtUtc" IS NOT NULL);""");
            migrationBuilder.Sql("""CREATE FUNCTION platform.find_organizations_with_released_files(released_before_utc timestamp with time zone) RETURNS SETOF uuid LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog AS $function$ SELECT DISTINCT file."TenantId" FROM tenant."StoredFiles" file WHERE file."ReleasedAtUtc" < released_before_utc ORDER BY file."TenantId" $function$;""");
            migrationBuilder.Sql("REVOKE ALL ON FUNCTION platform.find_organizations_with_released_files(timestamp with time zone) FROM PUBLIC;");
            migrationBuilder.Sql("GRANT EXECUTE ON FUNCTION platform.find_organizations_with_released_files(timestamp with time zone) TO mt_app;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("DROP FUNCTION platform.find_organizations_with_released_files(timestamp with time zone);");
            migrationBuilder.Sql("""DROP POLICY stored_file_cleanup_discovery ON tenant."StoredFiles";""");
        }
    }
}
