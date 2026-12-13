using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations;

/// <summary>Agrega clases de autoría y su recibo privado, conservando las propuestas de acción que ya existen.</summary>
public partial class FormAuthoring : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
        migrationBuilder.AlterColumn<string>(name: "ActionId", schema: "tenant", table: "AssistantProposals",
            type: "character varying(80)", maxLength: 80, nullable: true, oldClrType: typeof(string),
            oldType: "character varying(80)", oldMaxLength: 80);
        migrationBuilder.AlterColumn<int>(name: "ActionVersion", schema: "tenant", table: "AssistantProposals",
            type: "integer", nullable: true, oldClrType: typeof(int), oldType: "integer");
        migrationBuilder.AddColumn<string>(name: "Content", schema: "tenant", table: "AssistantProposals",
            type: "jsonb", nullable: true);
        migrationBuilder.Sql("ALTER TABLE tenant.\"AssistantProposals\" ADD CONSTRAINT \"CK_AssistantProposals_KindContent\" CHECK ((\"Kind\" = 'Action' AND \"ActionId\" IS NOT NULL AND \"ActionVersion\" IS NOT NULL AND \"Content\" IS NULL) OR (\"Kind\" IN ('Form', 'Catalog', 'CatalogImport') AND \"ActionId\" IS NULL AND \"ActionVersion\" IS NULL AND jsonb_typeof(\"Content\") = 'object' AND \"Content\" IS NOT NULL)) NOT VALID;");

        migrationBuilder.CreateTable(name: "FormAuthoringOutcomes", schema: "tenant", columns: table => new
            {
                TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                ProposalId = table.Column<Guid>(type: "uuid", nullable: false),
                CreatedId = table.Column<Guid>(type: "uuid", nullable: false),
                Kind = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                Provenance = table.Column<string>(type: "jsonb", nullable: false),
                RequestedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                TurnId = table.Column<Guid>(type: "uuid", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_FormAuthoringOutcomes", row => new { row.TenantId, row.ProposalId });
                table.CheckConstraint("CK_FormAuthoringOutcomes_Kind", "\"Kind\" IN ('Form', 'Catalog', 'CatalogImport')");
                table.ForeignKey("FK_FormAuthoringOutcomes_Tenants_TenantId", row => row.TenantId,
                    principalSchema: "platform", principalTable: "Tenants", principalColumn: "Id", onDelete: ReferentialAction.Restrict);
            });
        migrationBuilder.CreateIndex(name: "IX_FormAuthoringOutcomes_TenantId_RequestedByUserId", schema: "tenant",
            table: "FormAuthoringOutcomes", columns: new[] { "TenantId", "RequestedByUserId" });
        migrationBuilder.EnableTenantRls("tenant", "FormAuthoringOutcomes");
        migrationBuilder.Sql("""GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE tenant."FormAuthoringOutcomes" TO mt_app;""");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
        migrationBuilder.Sql("LOCK TABLE tenant.\"AssistantProposals\", tenant.\"FormAuthoringOutcomes\" IN ACCESS EXCLUSIVE MODE; ALTER TABLE tenant.\"AssistantProposals\" NO FORCE ROW LEVEL SECURITY; ALTER TABLE tenant.\"FormAuthoringOutcomes\" NO FORCE ROW LEVEL SECURITY; DO $$ BEGIN IF EXISTS (SELECT 1 FROM tenant.\"AssistantProposals\" WHERE \"Kind\" <> 'Action') OR EXISTS (SELECT 1 FROM tenant.\"FormAuthoringOutcomes\") THEN RAISE EXCEPTION 'Forms authoring cannot be represented by the previous schema.'; END IF; END $$; ALTER TABLE tenant.\"AssistantProposals\" FORCE ROW LEVEL SECURITY; ALTER TABLE tenant.\"FormAuthoringOutcomes\" FORCE ROW LEVEL SECURITY;");
        migrationBuilder.DropTable(name: "FormAuthoringOutcomes", schema: "tenant");
        migrationBuilder.DropCheckConstraint(name: "CK_AssistantProposals_KindContent", schema: "tenant", table: "AssistantProposals");
        migrationBuilder.DropColumn(name: "Content", schema: "tenant", table: "AssistantProposals");
        migrationBuilder.AlterColumn<string>(name: "ActionId", schema: "tenant", table: "AssistantProposals",
            type: "character varying(80)", maxLength: 80, oldClrType: typeof(string),
            oldType: "character varying(80)", oldMaxLength: 80, oldNullable: true);
        migrationBuilder.AlterColumn<int>(name: "ActionVersion", schema: "tenant", table: "AssistantProposals",
            type: "integer", oldClrType: typeof(int), oldType: "integer", oldNullable: true);
    }
}
