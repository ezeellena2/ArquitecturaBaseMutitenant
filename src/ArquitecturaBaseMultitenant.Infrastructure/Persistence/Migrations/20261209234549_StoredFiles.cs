using System;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class StoredFiles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            // ADR 0060: ambas tablas son aditivas; la versión anterior sigue leyendo sus propios adjuntos.
            migrationBuilder.CreateTable(
                name: "PlatformStoredFiles",
                schema: "platform",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Use = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    StorageKey = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ThumbnailKey = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    FileName = table.Column<byte[]>(type: "bytea", nullable: false),
                    MediaType = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    ByteLength = table.Column<long>(type: "bigint", nullable: false),
                    Sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Width = table.Column<int>(type: "integer", nullable: true),
                    Height = table.Column<int>(type: "integer", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ReleasedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlatformStoredFiles", x => x.Id);
                });
            migrationBuilder.Sql("""GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE platform."PlatformStoredFiles" TO mt_app;""");

            migrationBuilder.CreateTable(
                name: "StoredFiles",
                schema: "tenant",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Use = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    StorageKey = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ThumbnailKey = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    FileName = table.Column<byte[]>(type: "bytea", nullable: false),
                    MediaType = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    ByteLength = table.Column<long>(type: "bigint", nullable: false),
                    Sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Width = table.Column<int>(type: "integer", nullable: true),
                    Height = table.Column<int>(type: "integer", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ReleasedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StoredFiles", x => new { x.TenantId, x.Id });
                    table.ForeignKey(
                        name: "FK_StoredFiles_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });
            migrationBuilder.EnableTenantRls("tenant", "StoredFiles");
            migrationBuilder.Sql("""GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE tenant."StoredFiles" TO mt_app;""");

            migrationBuilder.CreateIndex(
                name: "IX_PlatformStoredFiles_ReleasedAtUtc_Id",
                schema: "platform",
                table: "PlatformStoredFiles",
                columns: new[] { "ReleasedAtUtc", "Id" },
                filter: "\"ReleasedAtUtc\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_PlatformStoredFiles_StorageKey",
                schema: "platform",
                table: "PlatformStoredFiles",
                column: "StorageKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PlatformStoredFiles_ThumbnailKey",
                schema: "platform",
                table: "PlatformStoredFiles",
                column: "ThumbnailKey",
                unique: true,
                filter: "\"ThumbnailKey\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_StoredFiles_TenantId_ReleasedAtUtc_Id",
                schema: "tenant",
                table: "StoredFiles",
                columns: new[] { "TenantId", "ReleasedAtUtc", "Id" },
                filter: "\"ReleasedAtUtc\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_StoredFiles_TenantId_StorageKey",
                schema: "tenant",
                table: "StoredFiles",
                columns: new[] { "TenantId", "StorageKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_StoredFiles_TenantId_ThumbnailKey",
                schema: "tenant",
                table: "StoredFiles",
                columns: new[] { "TenantId", "ThumbnailKey" },
                unique: true,
                filter: "\"ThumbnailKey\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("""LOCK TABLE tenant."StoredFiles" IN ACCESS EXCLUSIVE MODE; ALTER TABLE tenant."StoredFiles" NO FORCE ROW LEVEL SECURITY; DO $$ BEGIN IF EXISTS (SELECT 1 FROM tenant."StoredFiles") THEN RAISE EXCEPTION 'Stored files cannot be represented by the previous schema.'; END IF; END $$; ALTER TABLE tenant."StoredFiles" FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""LOCK TABLE platform."PlatformStoredFiles" IN ACCESS EXCLUSIVE MODE; DO $$ BEGIN IF EXISTS (SELECT 1 FROM platform."PlatformStoredFiles") THEN RAISE EXCEPTION 'Platform stored files cannot be represented by the previous schema.'; END IF; END $$;""");

            migrationBuilder.DropTable(
                name: "PlatformStoredFiles",
                schema: "platform");

            migrationBuilder.DropTable(
                name: "StoredFiles",
                schema: "tenant");
        }
    }
}
