using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>Pedidos privados de la cuenta y rutas de preparación y vencimiento.</summary>
    public partial class PersonalDataExports : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.CreateTable(
                name: "DataExports",
                schema: "platform",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    RecipientKey = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    State = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    RequestedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ReadyAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ExpiresAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    FileId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DataExports", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DataExports_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalSchema: "identity",
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DataExports_ExpiresAtUtc_Id",
                schema: "platform",
                table: "DataExports",
                columns: new[] { "ExpiresAtUtc", "Id" },
                filter: "\"FileId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_DataExports_FileId",
                schema: "platform",
                table: "DataExports",
                column: "FileId",
                unique: true,
                filter: "\"FileId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_DataExports_UserId",
                schema: "platform",
                table: "DataExports",
                column: "UserId",
                unique: true,
                filter: "\"State\" IN ('Queued', 'Processing')");

            migrationBuilder.CreateIndex(
                name: "IX_DataExports_UserId_Id",
                schema: "platform",
                table: "DataExports",
                columns: new[] { "UserId", "Id" });
            migrationBuilder.Sql("""GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE platform."DataExports" TO mt_app;""");
            AddDataExportRoutes(migrationBuilder);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("""
                LOCK TABLE platform."DataExports" IN ACCESS EXCLUSIVE MODE; DO $$ BEGIN IF EXISTS (SELECT 1 FROM platform."DataExports") THEN RAISE EXCEPTION 'Personal data exports cannot be represented by the previous schema.'; END IF; END $$;
                """);
            RemoveDataExportRoutes(migrationBuilder);
            migrationBuilder.DropTable(
                name: "DataExports",
                schema: "platform");
        }
    }
}
