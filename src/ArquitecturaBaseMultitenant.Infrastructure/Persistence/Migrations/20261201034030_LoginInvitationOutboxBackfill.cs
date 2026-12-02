using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Carga <c>OutboxMessageId</c> en las invitaciones pendientes que ya estaban en <c>identity.LoginInvitations</c> antes de
    /// <c>OutboxAndLoginInvitationRetention</c> (KAN-63). Va aparte de la migración que agrega la columna (guía de migración):
    /// allá el <c>ADD COLUMN</c> retiene ACCESS EXCLUSIVE hasta el commit, y recorrer las organizaciones con ese bloqueo frenaba
    /// toda lectura de la tabla. Acá el <c>UPDATE</c> toma ROW EXCLUSIVE, que no frena lecturas ni escrituras de otras filas, y
    /// toca solo las filas sin el dato: las que el trigger ya cargó quedan como están. Cada organización se lee en su alcance
    /// (<c>app.tenant_id</c>), porque <c>tenant.Invitations</c> tiene la RLS forzada y el dueño que migra no la saltea.
    /// </summary>
    public partial class LoginInvitationOutboxBackfill : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");

            migrationBuilder.Sql("""DO $bootstrap$ DECLARE organization_id uuid; DECLARE previous_scope text := current_setting('app.tenant_id', true); BEGIN FOR organization_id IN SELECT "Id" FROM platform."Tenants" WHERE "Kind" = 'Business' LOOP PERFORM set_config('app.tenant_id', organization_id::text, true); UPDATE identity."LoginInvitations" target SET "OutboxMessageId" = source."OutboxMessageId" FROM tenant."Invitations" source WHERE target."TenantId" = organization_id AND target."OutboxMessageId" IS NULL AND source."TenantId" = organization_id AND source."Id" = target."InvitationId" AND source."Status" = 'Pending' AND source."OutboxMessageId" IS NOT NULL; END LOOP; PERFORM set_config('app.tenant_id', coalesce(previous_scope, ''), true); END $bootstrap$;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Nada que deshacer: el Down de OutboxAndLoginInvitationRetention quita la columna con lo que se cargó acá.
        }
    }
}
