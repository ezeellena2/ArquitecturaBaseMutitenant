using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FormTemplatePublishedCategory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.AddColumn<Guid>(name: "PublishedCategoryId", schema: "platform", table: "FormTemplates", type: "uuid", nullable: true);
            migrationBuilder.Sql("""ALTER TABLE platform."FormTemplates" ADD CONSTRAINT "FK_FormTemplates_FormTemplateCategories_PublishedCategoryId" FOREIGN KEY ("PublishedCategoryId") REFERENCES platform."FormTemplateCategories" ("Id") ON DELETE RESTRICT NOT VALID;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.Sql("""LOCK TABLE platform."FormTemplates" IN ACCESS EXCLUSIVE MODE;""");
            migrationBuilder.Sql("""DO $$ BEGIN IF EXISTS (SELECT 1 FROM platform."FormTemplates" WHERE "PublishedCategoryId" IS NOT NULL AND "PublishedCategoryId" <> "CategoryId") THEN RAISE EXCEPTION 'FormTemplatePublishedCategory cannot be reverted with a different published category'; END IF; END $$;""");
            migrationBuilder.DropForeignKey(name: "FK_FormTemplates_FormTemplateCategories_PublishedCategoryId", schema: "platform", table: "FormTemplates");
            migrationBuilder.DropColumn(name: "PublishedCategoryId", schema: "platform", table: "FormTemplates");
        }
    }
}
