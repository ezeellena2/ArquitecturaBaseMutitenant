using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations;

public sealed partial class FormDocumentAuthoring : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
        migrationBuilder.AddColumn<byte[]>(name: "AuthoringProposal", schema: "tenant", table: "FormDocuments", type: "bytea", nullable: true);
        migrationBuilder.AddColumn<Guid>(name: "BuiltDefinitionId", schema: "tenant", table: "FormDocuments", type: "uuid", nullable: true);
        migrationBuilder.Sql("""ALTER TABLE tenant."FormDocuments" ADD CONSTRAINT "FK_FormDocuments_BuiltDefinition" FOREIGN KEY ("TenantId", "BuiltDefinitionId") REFERENCES tenant."FormDefinitions" ("TenantId", "Id") ON DELETE RESTRICT NOT VALID;""");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
        migrationBuilder.DropForeignKey(name: "FK_FormDocuments_BuiltDefinition", schema: "tenant", table: "FormDocuments");
        migrationBuilder.DropColumn(name: "AuthoringProposal", schema: "tenant", table: "FormDocuments");
        migrationBuilder.DropColumn(name: "BuiltDefinitionId", schema: "tenant", table: "FormDocuments");
    }
}
