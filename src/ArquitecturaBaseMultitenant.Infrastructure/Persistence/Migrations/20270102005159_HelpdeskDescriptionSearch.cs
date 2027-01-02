using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class HelpdeskDescriptionSearch : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // La lista busca en la descripción junto al título y al número. Sin este índice, los tres se recorren enteros.
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_HelpdeskRequests_Description_search";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_HelpdeskRequests_Description_search" ON tenant."HelpdeskRequests" USING gin (public.f_unaccent(lower("Description")) public.gin_trgm_ops);""", suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_HelpdeskRequests_Description_search";""", suppressTransaction: true);
        }
    }
}
