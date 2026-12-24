using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AssistantOperationSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.AddColumn<byte[]>(
                name: "EncryptedSpeechApiKey",
                schema: "platform",
                table: "AssistantPlatformSettings",
                type: "bytea",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "HasSpeechKeyOverride",
                schema: "platform",
                table: "AssistantPlatformSettings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "MaskedSpeechKeySuffix",
                schema: "platform",
                table: "AssistantPlatformSettings",
                type: "character varying(4)",
                maxLength: 4,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Operations",
                schema: "platform",
                table: "AssistantPlatformSettings",
                type: "jsonb",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("""LOCK TABLE platform."AssistantPlatformSettings" IN ACCESS EXCLUSIVE MODE;""");
            migrationBuilder.Sql("""DO $$ BEGIN IF EXISTS (SELECT 1 FROM platform."AssistantPlatformSettings" WHERE "Operations" IS NOT NULL OR "HasSpeechKeyOverride") THEN RAISE EXCEPTION 'Cannot lose assistant operation settings'; END IF; END $$;""");

            migrationBuilder.DropColumn(
                name: "EncryptedSpeechApiKey",
                schema: "platform",
                table: "AssistantPlatformSettings");

            migrationBuilder.DropColumn(
                name: "HasSpeechKeyOverride",
                schema: "platform",
                table: "AssistantPlatformSettings");

            migrationBuilder.DropColumn(
                name: "MaskedSpeechKeySuffix",
                schema: "platform",
                table: "AssistantPlatformSettings");

            migrationBuilder.DropColumn(
                name: "Operations",
                schema: "platform",
                table: "AssistantPlatformSettings");
        }
    }
}
