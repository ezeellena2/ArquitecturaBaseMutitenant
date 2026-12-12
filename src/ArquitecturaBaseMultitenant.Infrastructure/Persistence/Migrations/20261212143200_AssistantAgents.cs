using System;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AssistantAgents : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.AddColumn<int>(
                name: "MaxFormOffersPerDay",
                schema: "platform",
                table: "AssistantPlatformSettings",
                type: "integer",
                nullable: false,
                defaultValue: 50);

            migrationBuilder.AddColumn<int>(
                name: "MaxRepliesPerDay",
                schema: "platform",
                table: "AssistantPlatformSettings",
                type: "integer",
                nullable: false,
                defaultValue: 30);

            migrationBuilder.AddColumn<int>(
                name: "MaxReplyLength",
                schema: "platform",
                table: "AssistantPlatformSettings",
                type: "integer",
                nullable: false,
                defaultValue: 600);

            migrationBuilder.CreateTable(
                name: "AssistantAgents",
                schema: "tenant",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ModifiedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    IsPrimary = table.Column<bool>(type: "boolean", nullable: false),
                    Profile = table.Column<string>(type: "jsonb", nullable: true),
                    Cases = table.Column<string>(type: "jsonb", nullable: false),
                    Limits = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AssistantAgents", x => new { x.TenantId, x.Id });
                    table.ForeignKey(
                        name: "FK_AssistantAgents_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AssistantKnowledge",
                schema: "tenant",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ModifiedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    Sections = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AssistantKnowledge", x => new { x.TenantId, x.Id });
                    table.ForeignKey(
                        name: "FK_AssistantKnowledge_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AssistantAgents_TenantId",
                schema: "tenant",
                table: "AssistantAgents",
                column: "TenantId",
                unique: true,
                filter: "\"IsPrimary\"");

            migrationBuilder.CreateIndex(
                name: "IX_AssistantKnowledge_TenantId",
                schema: "tenant",
                table: "AssistantKnowledge",
                column: "TenantId",
                unique: true);

            migrationBuilder.EnableTenantRls("tenant", "AssistantAgents");
            migrationBuilder.EnableTenantRls("tenant", "AssistantKnowledge");
            migrationBuilder.Sql("""GRANT SELECT, INSERT, UPDATE ON TABLE tenant."AssistantAgents", tenant."AssistantKnowledge" TO mt_app;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.Sql("""LOCK TABLE platform."AssistantPlatformSettings", tenant."AssistantAgents", tenant."AssistantKnowledge" IN ACCESS EXCLUSIVE MODE;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."AssistantAgents" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."AssistantKnowledge" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""DO $$ BEGIN IF EXISTS (SELECT 1 FROM tenant."AssistantAgents") OR EXISTS (SELECT 1 FROM tenant."AssistantKnowledge") OR EXISTS (SELECT 1 FROM platform."AssistantPlatformSettings" WHERE "MaxReplyLength" <> 600 OR "MaxRepliesPerDay" <> 30 OR "MaxFormOffersPerDay" <> 50) THEN RAISE EXCEPTION 'AssistantAgents cannot be reverted with configured agents or limits'; END IF; END $$;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."AssistantAgents" FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."AssistantKnowledge" FORCE ROW LEVEL SECURITY;""");

            migrationBuilder.DropTable(
                name: "AssistantAgents",
                schema: "tenant");

            migrationBuilder.DropTable(
                name: "AssistantKnowledge",
                schema: "tenant");

            migrationBuilder.DropColumn(
                name: "MaxFormOffersPerDay",
                schema: "platform",
                table: "AssistantPlatformSettings");

            migrationBuilder.DropColumn(
                name: "MaxRepliesPerDay",
                schema: "platform",
                table: "AssistantPlatformSettings");

            migrationBuilder.DropColumn(
                name: "MaxReplyLength",
                schema: "platform",
                table: "AssistantPlatformSettings");
        }
    }
}
