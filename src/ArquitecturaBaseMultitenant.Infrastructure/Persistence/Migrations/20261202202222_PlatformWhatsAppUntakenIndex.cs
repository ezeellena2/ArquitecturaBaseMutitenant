using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// KAN-189: índice parcial aditivo para el conteo de consultas sin tomar en Plataforma (<c>AssigneeUserId IS NULL</c>),
    /// creado con <c>CONCURRENTLY</c> para no bloquear lecturas ni escrituras de las copias activas (ADR 0060, KAN-33).
    /// </summary>
    public partial class PlatformWhatsAppUntakenIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS platform."IX_PlatformWhatsAppChats_Untaken";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_PlatformWhatsAppChats_Untaken" ON platform."PlatformWhatsAppChats" ("LastMessageAtUtc", "Id") WHERE "AssigneeUserId" IS NULL;""", suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS platform."IX_PlatformWhatsAppChats_Untaken";""", suppressTransaction: true);
        }
    }
}
