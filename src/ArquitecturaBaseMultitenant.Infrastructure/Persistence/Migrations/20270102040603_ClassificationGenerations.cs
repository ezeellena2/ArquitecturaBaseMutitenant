using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ClassificationGenerations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            // Vacío para una copia anterior. Las reservas sin referencia conservan el máximo.
            migrationBuilder.AddColumn<string>(
                name: "GenerationId",
                schema: "platform",
                table: "PlatformClassificationOffers",
                type: "character varying(128)",
                maxLength: 128,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.Sql("""LOCK TABLE platform."PlatformClassificationOffers" IN ACCESS EXCLUSIVE MODE;""");
            // Sin la referencia ya no se podría acreditar un cargo pendiente.
            migrationBuilder.Sql("""DO $$ BEGIN IF EXISTS (SELECT FROM platform."PlatformClassificationOffers" WHERE "GenerationId" IS NOT NULL AND "Reference" IS NULL) THEN RAISE EXCEPTION 'Cannot remove generations with pending charges'; END IF; END $$;""");
            migrationBuilder.DropColumn(
                name: "GenerationId",
                schema: "platform",
                table: "PlatformClassificationOffers");
        }
    }
}
