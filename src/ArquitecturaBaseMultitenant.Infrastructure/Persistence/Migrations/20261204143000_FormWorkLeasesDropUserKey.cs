using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Suelta la clave vieja de la barrera de Formularios, <c>(TenantId, UserId)</c>, con la del carril ya válida y anotada por
    /// <c>FormRecordsReadIndexes</c>: el índice viejo sale en una migración posterior a la que crea el nuevo
    /// (<c>docs/guides/migracion.md</c>, punto 3). Va sola y con <c>CONCURRENTLY</c>, y su reintento no toca la clave del carril, el
    /// árbitro del <c>ON CONFLICT ("TenantId", "UserId", "Lane")</c> de <c>FormWorkLeaseStore</c>.
    /// <para>
    /// Excepción de la ADR 0060 (spec E15, §Datos): la clave vieja sale en el mismo despliegue que entra la nueva, sin conservarla uno
    /// más, porque todavía no hay despliegue (la E10 va después del bloque, decisión 123). Una imagen anterior que atendiera con este
    /// esquema no encontraría el árbitro de su <c>ON CONFLICT ("TenantId", "UserId")</c> y no podría tomar la barrera de los
    /// catálogos: volver a ella pide antes la vuelta atrás de la E15.
    /// </para>
    /// <para>
    /// <c>Down</c> vuelve a armar la clave vieja con la del carril en su lugar, que se va recién con la columna <c>Lane</c> en
    /// <c>FormRecordsRead.Down</c>: su reintento suelta solo la vieja, que la Api de la E15 no usa, y la arma de nuevo si un corte la
    /// dejó inválida. Si una persona tiene a la vez una barrera de cada carril, armarla falla y la vuelta atrás se frena con la clave
    /// del carril intacta. La negativa a volver atrás corre antes, en <c>SystemRoleFormRecordsExport.Down</c>.
    /// </para>
    /// </summary>
    public partial class FormWorkLeasesDropUserKey : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormWorkLeases_TenantId_UserId";""", suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormWorkLeases_TenantId_UserId";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE UNIQUE INDEX CONCURRENTLY "IX_FormWorkLeases_TenantId_UserId" ON tenant."FormWorkLeases" ("TenantId", "UserId");""", suppressTransaction: true);
        }
    }
}
