using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class OutboxRetentionIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS identity."IX_LoginInvitations_OutboxMessageId";""", suppressTransaction: true);

            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_LoginInvitations_OutboxMessageId" ON identity."LoginInvitations" ("OutboxMessageId") WHERE "OutboxMessageId" IS NOT NULL;""", suppressTransaction: true);

            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS identity."IX_AspNetUsers_OperatorInvitationOutboxMessageId";""", suppressTransaction: true);

            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_AspNetUsers_OperatorInvitationOutboxMessageId" ON identity."AspNetUsers" ("OperatorInvitationOutboxMessageId") WHERE "Status" = 'Active' AND "OperatorInvitationExpiresAtUtc" IS NOT NULL AND "OperatorInvitationOutboxMessageId" IS NOT NULL;""", suppressTransaction: true);

            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS platform."IX_OutboxMessages_Retention";""", suppressTransaction: true);

            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_OutboxMessages_Retention" ON platform."OutboxMessages" (COALESCE("SentAtUtc", "CreatedAtUtc"), "Id") WHERE ("Status" IN ('Sent', 'Cancelled', 'Uncertain') OR ("Status" = 'Failed' AND "NextAttemptAtUtc" IS NULL)) AND "LeaseId" IS NULL;""", suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS platform."IX_OutboxMessages_Retention";""", suppressTransaction: true);

            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS identity."IX_AspNetUsers_OperatorInvitationOutboxMessageId";""", suppressTransaction: true);

            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS identity."IX_LoginInvitations_OutboxMessageId";""", suppressTransaction: true);
        }
    }
}
