using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// KAN-118: índices aditivos para la atención de WhatsApp, creados con <c>CONCURRENTLY</c> para no bloquear lecturas ni
    /// escrituras de las copias activas (ADR 0060, docs/guides/migracion.md).
    /// <list type="bullet">
    /// <item><c>IX_WhatsAppChats_Untaken</c>: conversaciones sin operador (<c>AssigneeUserId IS NULL</c>) por bandeja y último
    /// mensaje, para el conteo periódico de la insignia y el filtro «Sin tomar».</item>
    /// <item><c>IX_WhatsAppChats_Assignee</c>: conversaciones por <c>AssigneeUserId</c> y último mensaje dentro de la bandeja,
    /// para «Mías» y el conteo de tomadas de las personas que tienen una parte de la bandeja (si tienen casi toda, PostgreSQL
    /// puede leerla por otro índice que empieza por <c>("TenantId", "Inbox")</c>).</item>
    /// </list>
    /// Con la RLS forzada, PostgreSQL usa como condición de índice solo lo leakproof: la igualdad de <c>uuid</c> y de texto y el
    /// <c>IS NULL</c> lo son, así que los dos entran como <c>mt_app</c>. Las etiquetas de los contactos no llevan un GIN nuevo:
    /// <c>&amp;&amp;</c> no es leakproof y bajo la RLS no entraría; ese filtro queda acotado a la organización por los índices
    /// con prefijo <c>TenantId</c>. Cada creación va precedida de <c>DROP INDEX CONCURRENTLY IF EXISTS</c>
    /// (<c>suppressTransaction: true</c>) para que un corte intermedio que haya dejado un índice inválido sea repetible por el
    /// bundle, que la corre con un <c>Command Timeout</c> alto. EF no lo escribe así: el SQL va a mano, y el modelo ya tiene
    /// los dos índices.
    /// </summary>
    public partial class WhatsAppChatIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_WhatsAppChats_Assignee";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_WhatsAppChats_Assignee" ON tenant."WhatsAppChats" ("TenantId", "Inbox", "AssigneeUserId", "LastMessageAtUtc", "Id");""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_WhatsAppChats_Untaken";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_WhatsAppChats_Untaken" ON tenant."WhatsAppChats" ("TenantId", "Inbox", "LastMessageAtUtc", "Id") WHERE "AssigneeUserId" IS NULL;""", suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_WhatsAppChats_Untaken";""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_WhatsAppChats_Assignee";""", suppressTransaction: true);
        }
    }
}
