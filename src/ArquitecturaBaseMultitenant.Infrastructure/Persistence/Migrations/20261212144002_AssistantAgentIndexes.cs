using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations;

public partial class AssistantAgentIndexes : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""SET lock_timeout = '5s';""", suppressTransaction: true);
        migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_AssistantAgents_TenantId_NormalizedName";""", suppressTransaction: true);
        migrationBuilder.Sql("""CREATE UNIQUE INDEX CONCURRENTLY "IX_AssistantAgents_TenantId_NormalizedName" ON tenant."AssistantAgents" ("TenantId", "NormalizedName");""", suppressTransaction: true);
        migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_AssistantAgents_TenantId_Name_Id";""", suppressTransaction: true);
        migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_AssistantAgents_TenantId_Name_Id" ON tenant."AssistantAgents" ("TenantId", "Name", "Id");""", suppressTransaction: true);
        migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_AssistantAgents_TenantId_IsPrimary_Id";""", suppressTransaction: true);
        migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_AssistantAgents_TenantId_IsPrimary_Id" ON tenant."AssistantAgents" ("TenantId", "IsPrimary", "Id");""", suppressTransaction: true);
        migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_AssistantAgents_TenantId_IsActive_Id";""", suppressTransaction: true);
        migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_AssistantAgents_TenantId_IsActive_Id" ON tenant."AssistantAgents" ("TenantId", "IsActive", "Id");""", suppressTransaction: true);
        migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_AssistantAgents_Search_Name";""", suppressTransaction: true);
        migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_AssistantAgents_Search_Name" ON tenant."AssistantAgents" USING gin (public.f_unaccent(lower("Name")) public.gin_trgm_ops);""", suppressTransaction: true);
        migrationBuilder.Sql("""RESET lock_timeout;""", suppressTransaction: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // La migración anterior verifica si la reversión conserva los datos antes de quitar los índices de las columnas nuevas.
        // Los índices de orden y búsqueda de columnas anteriores siguen siendo compatibles con la versión previa.
    }
}
