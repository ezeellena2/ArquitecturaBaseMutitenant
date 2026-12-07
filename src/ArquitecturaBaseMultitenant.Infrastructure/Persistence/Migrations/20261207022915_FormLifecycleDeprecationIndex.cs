using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// E17 (§Datos de la spec): el índice parcial con que el worker de deprecación recorre, por organización y por su próxima revisión,
    /// solo los Flows publicados y sin deprecar. Va aparte de <c>FormLifecycle</c>, que agrega sus columnas, porque sobre una tabla que
    /// ya existe se crea con <c>CONCURRENTLY</c>, solo en su migración (docs/guides/migracion.md, paso 3). La condición es leakproof
    /// (igualdad de texto e <c>IS NULL</c>), así que entra como <c>mt_app</c> bajo la RLS forzada. Cada creación va precedida de
    /// <c>DROP INDEX CONCURRENTLY IF EXISTS</c> para que un corte que lo haya dejado inválido sea repetible. EF no lo escribe así: el
    /// SQL va a mano, y el modelo ya tiene el índice.
    /// </summary>
    public partial class FormLifecycleDeprecationIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_WhatsAppFlowBindings_DeprecationDue";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_WhatsAppFlowBindings_DeprecationDue" ON tenant."WhatsAppFlowBindings" ("TenantId", "DeprecationNextCheckAtUtc") WHERE "State" = 'Published' AND "DeprecatedAtUtc" IS NULL;""", suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_WhatsAppFlowBindings_DeprecationDue";""", suppressTransaction: true);
        }
    }
}
