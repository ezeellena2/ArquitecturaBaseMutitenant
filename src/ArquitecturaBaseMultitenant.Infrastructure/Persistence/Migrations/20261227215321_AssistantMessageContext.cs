using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AssistantMessageContext : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.AddColumn<string>(
                name: "ContextJson",
                schema: "platform",
                table: "PlatformAssistantMessages",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<Guid[]>(
                name: "SubjectMemberIds",
                schema: "platform",
                table: "PlatformAssistantMessages",
                type: "uuid[]",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ContextJson",
                schema: "tenant",
                table: "AssistantMessages",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<Guid[]>(
                name: "SubjectMemberIds",
                schema: "tenant",
                table: "AssistantMessages",
                type: "uuid[]",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            // Se niega antes que perder contextos de pantalla, fuentes o membresías citadas sin cuenta que el esquema anterior no representa.
            // La RLS forzada de tenant."AssistantMessages" aplica también a mt_owner: sin NO FORCE la guarda no vería filas de organizaciones.
            migrationBuilder.Sql("""LOCK TABLE tenant."AssistantMessages", platform."PlatformAssistantMessages" IN ACCESS EXCLUSIVE MODE; ALTER TABLE tenant."AssistantMessages" NO FORCE ROW LEVEL SECURITY; DO $$ BEGIN IF EXISTS (SELECT 1 FROM tenant."AssistantMessages" WHERE "ContextJson" IS NOT NULL OR ("SubjectMemberIds" IS NOT NULL AND cardinality("SubjectMemberIds") > 0)) OR EXISTS (SELECT 1 FROM platform."PlatformAssistantMessages" WHERE "ContextJson" IS NOT NULL OR ("SubjectMemberIds" IS NOT NULL AND cardinality("SubjectMemberIds") > 0)) THEN RAISE EXCEPTION 'Saved message context or member subjects cannot be represented by the previous schema.'; END IF; END $$; ALTER TABLE tenant."AssistantMessages" FORCE ROW LEVEL SECURITY;""");

            migrationBuilder.DropColumn(
                name: "ContextJson",
                schema: "platform",
                table: "PlatformAssistantMessages");

            migrationBuilder.DropColumn(
                name: "SubjectMemberIds",
                schema: "platform",
                table: "PlatformAssistantMessages");

            migrationBuilder.DropColumn(
                name: "ContextJson",
                schema: "tenant",
                table: "AssistantMessages");

            migrationBuilder.DropColumn(
                name: "SubjectMemberIds",
                schema: "tenant",
                table: "AssistantMessages");
        }
    }
}
