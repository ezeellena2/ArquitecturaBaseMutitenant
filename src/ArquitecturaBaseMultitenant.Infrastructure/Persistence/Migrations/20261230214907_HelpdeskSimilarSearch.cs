using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class HelpdeskSimilarSearch : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Índice de expresión para los prefijos del lector, fuera del modelo de EF.
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_HelpdeskRequests_Similar";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_HelpdeskRequests_Similar" ON tenant."HelpdeskRequests" USING gin (to_tsvector('simple'::regconfig, public.f_unaccent(lower("Title" || ' ' || "Description"))));""", suppressTransaction: true);
            // Con RLS, PostgreSQL puede descartar @@ como condición de índice. Acotar primero los candidatos visibles.
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_HelpdeskRequests_SimilarScope";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_HelpdeskRequests_SimilarScope" ON tenant."HelpdeskRequests" ("TenantId") WHERE "Status" IN ('Received', 'InProgress') AND "Visibility" = 'Shared' AND "Origin" IN ('Web', 'Assistant', 'WhatsApp');""", suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_HelpdeskRequests_SimilarScope";""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_HelpdeskRequests_Similar";""", suppressTransaction: true);
        }
    }
}
