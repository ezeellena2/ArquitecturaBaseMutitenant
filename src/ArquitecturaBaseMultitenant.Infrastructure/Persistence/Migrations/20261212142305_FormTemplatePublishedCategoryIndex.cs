using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FormTemplatePublishedCategoryIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET lock_timeout = '5s';""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS platform."IX_FormTemplates_PublishedCategoryId";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_FormTemplates_PublishedCategoryId" ON platform."FormTemplates" ("PublishedCategoryId");""", suppressTransaction: true);
            migrationBuilder.Sql("""ALTER TABLE platform."FormTemplates" VALIDATE CONSTRAINT "FK_FormTemplates_FormTemplateCategories_PublishedCategoryId";""", suppressTransaction: true);
            migrationBuilder.Sql("""RESET lock_timeout;""", suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // FormTemplatePublishedCategory quita el índice con la columna después de comprobar que no se pierde la asignación.
        }
    }
}
