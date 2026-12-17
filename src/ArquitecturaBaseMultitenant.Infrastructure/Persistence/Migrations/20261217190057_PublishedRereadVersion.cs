using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PublishedRereadVersion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.AddColumn<Guid>(
                name: "LastPublishedRereadVersionId",
                schema: "tenant",
                table: "FormDocuments",
                type: "uuid",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            // Sin la marca, una página atrasada podría solicitar otra extracción de pago.
            migrationBuilder.Sql("""LOCK TABLE tenant."FormDocuments" IN ACCESS EXCLUSIVE MODE; ALTER TABLE tenant."FormDocuments" NO FORCE ROW LEVEL SECURITY; DO $$ BEGIN IF EXISTS (SELECT 1 FROM tenant."FormDocuments" WHERE "LastPublishedRereadVersionId" IS NOT NULL) THEN RAISE EXCEPTION 'Cannot discard published reread history.'; END IF; END $$; ALTER TABLE tenant."FormDocuments" FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.DropColumn(
                name: "LastPublishedRereadVersionId",
                schema: "tenant",
                table: "FormDocuments");
        }
    }
}
