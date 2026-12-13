using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations;

/// <summary>Procedencia y estado de aprobación de los catálogos propuestos, aditivos para los catálogos existentes.</summary>
public partial class FormCatalogProposals : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");

        // ADR 0060, excepción de la E25: los catálogos propuestos se escriben en esta versión sin un despliegue previo.
        // Una versión vieja leería el catálogo como inactivo y permitiría reactivarlo por PUT. La E10 inicial despliega el bloque completo.
        migrationBuilder.AddColumn<string>(name: "Proposal", schema: "tenant", table: "FormCatalogs", type: "jsonb", nullable: true);
        migrationBuilder.AddColumn<string>(name: "ProposalState", schema: "tenant", table: "FormCatalogs",
            type: "character varying(60)", maxLength: 60, nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
        migrationBuilder.Sql("""LOCK TABLE tenant."FormCatalogs" IN ACCESS EXCLUSIVE MODE; ALTER TABLE tenant."FormCatalogs" NO FORCE ROW LEVEL SECURITY; DO $$ BEGIN IF EXISTS (SELECT 1 FROM tenant."FormCatalogs" WHERE "Proposal" IS NOT NULL OR "ProposalState" IS NOT NULL) THEN RAISE EXCEPTION 'Catalog proposal attribution cannot be represented by the previous schema.'; END IF; END $$; ALTER TABLE tenant."FormCatalogs" FORCE ROW LEVEL SECURITY;""");

        migrationBuilder.DropColumn(name: "Proposal", schema: "tenant", table: "FormCatalogs");
        migrationBuilder.DropColumn(name: "ProposalState", schema: "tenant", table: "FormCatalogs");
    }
}
