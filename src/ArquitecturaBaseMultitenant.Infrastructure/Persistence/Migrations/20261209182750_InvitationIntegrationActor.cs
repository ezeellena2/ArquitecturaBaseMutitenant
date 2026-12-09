using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InvitationIntegrationActor : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");

            migrationBuilder.AlterColumn<Guid>(
                name: "InviterUserId",
                schema: "tenant",
                table: "Invitations",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<Guid>(
                name: "InviterIntegrationCredentialId",
                schema: "tenant",
                table: "Invitations",
                type: "uuid",
                nullable: true);

            migrationBuilder.Sql("""ALTER TABLE tenant."Invitations" ADD CONSTRAINT "FK_Invitations_IntegrationCredential" FOREIGN KEY ("TenantId", "InviterIntegrationCredentialId") REFERENCES tenant."IntegrationCredentials" ("TenantId", "Id") ON DELETE RESTRICT NOT VALID;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");

            // La versión anterior exige un usuario. Se conserva el actor de las invitaciones que ya se emitieron.
            // La migración corre como dueño sin organización: ve las filas solo dentro de la guarda y recupera FORCE RLS.
            migrationBuilder.Sql("""LOCK TABLE tenant."Invitations" IN ACCESS EXCLUSIVE MODE; ALTER TABLE tenant."Invitations" NO FORCE ROW LEVEL SECURITY; DO $$ BEGIN IF EXISTS (SELECT 1 FROM tenant."Invitations" WHERE "InviterIntegrationCredentialId" IS NOT NULL OR "InviterUserId" IS NULL) THEN RAISE EXCEPTION 'An integration inviter cannot be represented by the previous schema.'; END IF; END $$; ALTER TABLE tenant."Invitations" FORCE ROW LEVEL SECURITY;""");

            migrationBuilder.DropForeignKey(
                name: "FK_Invitations_IntegrationCredential",
                schema: "tenant",
                table: "Invitations");

            migrationBuilder.DropColumn(
                name: "InviterIntegrationCredentialId",
                schema: "tenant",
                table: "Invitations");

            migrationBuilder.AlterColumn<Guid>(
                name: "InviterUserId",
                schema: "tenant",
                table: "Invitations",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);
        }
    }
}
