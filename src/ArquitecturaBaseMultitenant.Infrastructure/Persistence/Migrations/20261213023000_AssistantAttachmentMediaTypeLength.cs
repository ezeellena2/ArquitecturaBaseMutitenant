using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations;

/// <summary>Admite los tipos MIME de los documentos de Office en los adjuntos de empresa.</summary>
public partial class AssistantAttachmentMediaTypeLength : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
        migrationBuilder.AlterColumn<string>(name: "ContentType", schema: "tenant", table: "AssistantAttachments",
            type: "character varying(128)", maxLength: 128, nullable: false, oldClrType: typeof(string),
            oldType: "character varying(60)", oldMaxLength: 60);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
        migrationBuilder.Sql("""LOCK TABLE tenant."AssistantAttachments" IN ACCESS EXCLUSIVE MODE;""");
        migrationBuilder.Sql("""ALTER TABLE tenant."AssistantAttachments" NO FORCE ROW LEVEL SECURITY;""");
        migrationBuilder.Sql("""DO $$ BEGIN IF EXISTS (SELECT 1 FROM tenant."AssistantAttachments" WHERE char_length("ContentType") > 60) THEN RAISE EXCEPTION 'An assistant attachment media type cannot be represented by the previous schema.'; END IF; END $$;""");
        migrationBuilder.Sql("""ALTER TABLE tenant."AssistantAttachments" FORCE ROW LEVEL SECURITY;""");
        migrationBuilder.AlterColumn<string>(name: "ContentType", schema: "tenant", table: "AssistantAttachments",
            type: "character varying(60)", maxLength: 60, nullable: false, oldClrType: typeof(string),
            oldType: "character varying(128)", oldMaxLength: 128);
    }
}
