using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>Cuántos días se conserva una novedad nueva. Las ya guardadas llevan su propio vencimiento.</summary>
    public partial class PlatformNoticeHistoryRetention : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.AddColumn<int>(
                name: "NoticeHistoryRetentionDays",
                schema: "platform",
                table: "PlatformSettings",
                type: "integer",
                nullable: false,
                defaultValue: 90);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.DropColumn(
                name: "NoticeHistoryRetentionDays",
                schema: "platform",
                table: "PlatformSettings");
        }
    }
}
