using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FormBankEntities : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.CreateTable(
                name: "BankEntities",
                schema: "platform",
                columns: table => new
                {
                    Code = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    SearchName = table.Column<string>(type: "character varying(202)", maxLength: 202, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BankEntities", x => x.Code);
                    table.CheckConstraint("CK_BankEntities_Code", "\"Code\" ~ '^[0-9]{3}$' AND \"Code\" <> '000'");
                });
            migrationBuilder.Sql("""GRANT SELECT, INSERT ON TABLE platform."BankEntities" TO mt_app;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("""LOCK TABLE platform."BankEntities" IN ACCESS EXCLUSIVE MODE;""");
            migrationBuilder.Sql("""DO $$ BEGIN IF EXISTS (SELECT 1 FROM platform."BankEntities") THEN RAISE EXCEPTION 'The bank entities catalog has data.'; END IF; END $$;""");

            migrationBuilder.DropTable(
                name: "BankEntities",
                schema: "platform");
        }
    }
}
