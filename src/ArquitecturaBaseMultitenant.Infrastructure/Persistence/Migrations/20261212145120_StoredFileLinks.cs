using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Rls;
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class StoredFileLinks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.AddColumn<DateTime>(
                name: "PrimaryReleasedAtUtc",
                schema: "tenant",
                table: "StoredFiles",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "StoredFileLinks",
                schema: "tenant",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    FileId = table.Column<Guid>(type: "uuid", nullable: false),
                    Use = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    ResourceId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StoredFileLinks", x => new { x.TenantId, x.Id });
                    table.ForeignKey(
                        name: "FK_StoredFileLinks_StoredFiles_TenantId_FileId",
                        columns: x => new { x.TenantId, x.FileId },
                        principalSchema: "tenant",
                        principalTable: "StoredFiles",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_StoredFileLinks_TenantId_FileId_Use_ResourceId",
                schema: "tenant",
                table: "StoredFileLinks",
                columns: new[] { "TenantId", "FileId", "Use", "ResourceId" },
                unique: true);
            migrationBuilder.EnableTenantRls("tenant", "StoredFileLinks");
            migrationBuilder.Sql("""GRANT SELECT, INSERT, DELETE ON TABLE tenant."StoredFileLinks" TO mt_app;""");
            // La versión anterior puede liberar su vínculo usando sólo ReleasedAtUtc. Mientras quede otro uso se conserva el archivo.
            migrationBuilder.Sql("""CREATE FUNCTION tenant.preserve_retained_stored_file() RETURNS trigger LANGUAGE plpgsql SET search_path = pg_catalog, pg_temp AS $$ BEGIN IF EXISTS (SELECT 1 FROM tenant."StoredFileLinks" WHERE "TenantId" = NEW."TenantId" AND "FileId" = NEW."Id") THEN NEW."PrimaryReleasedAtUtc" := COALESCE(NEW."PrimaryReleasedAtUtc", NEW."ReleasedAtUtc"); NEW."ReleasedAtUtc" := NULL; END IF; RETURN NEW; END; $$;""");
            migrationBuilder.Sql("""CREATE TRIGGER "TR_StoredFiles_PreserveRetained" BEFORE UPDATE OF "ReleasedAtUtc" ON tenant."StoredFiles" FOR EACH ROW WHEN (OLD."ReleasedAtUtc" IS NULL AND NEW."ReleasedAtUtc" IS NOT NULL) EXECUTE FUNCTION tenant.preserve_retained_stored_file();""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("""LOCK TABLE tenant."StoredFiles", tenant."StoredFileLinks" IN ACCESS EXCLUSIVE MODE;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."StoredFiles" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."StoredFileLinks" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""DO $$ BEGIN IF EXISTS (SELECT 1 FROM tenant."StoredFileLinks") OR EXISTS (SELECT 1 FROM tenant."StoredFiles" WHERE "PrimaryReleasedAtUtc" IS NOT NULL) THEN RAISE EXCEPTION 'The retained file links have data.'; END IF; END $$;""");
            migrationBuilder.Sql("""DROP TRIGGER "TR_StoredFiles_PreserveRetained" ON tenant."StoredFiles";""");
            migrationBuilder.Sql("""DROP FUNCTION tenant.preserve_retained_stored_file();""");
            migrationBuilder.Sql("""ALTER TABLE tenant."StoredFiles" FORCE ROW LEVEL SECURITY;""");

            migrationBuilder.DropTable(
                name: "StoredFileLinks",
                schema: "tenant");

            migrationBuilder.DropColumn(
                name: "PrimaryReleasedAtUtc",
                schema: "tenant",
                table: "StoredFiles");
        }
    }
}
