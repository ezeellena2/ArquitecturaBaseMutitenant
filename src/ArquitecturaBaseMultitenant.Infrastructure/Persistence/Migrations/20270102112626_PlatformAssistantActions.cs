using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Los reportes y los cambios preparados del Asistente de Plataforma: dos tablas nuevas del operador, sin organización, y las
    /// acciones selladas del turno, nulas en los de antes. Solo agrega: la versión anterior sigue andando sin mirarlas.
    /// </summary>
    public partial class PlatformAssistantActions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");

            migrationBuilder.AddColumn<string>(
                name: "OfferedActions",
                schema: "platform",
                table: "PlatformAssistantTurns",
                type: "jsonb",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PlatformAssistantProposals",
                schema: "platform",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    ConversationId = table.Column<Guid>(type: "uuid", nullable: false),
                    MessageId = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    ActionId = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    ActionVersion = table.Column<int>(type: "integer", nullable: true),
                    Values = table.Column<string>(type: "jsonb", nullable: false),
                    SealedJson = table.Column<string>(type: "jsonb", nullable: true),
                    TargetId = table.Column<Guid>(type: "uuid", nullable: true),
                    BaseVersion = table.Column<long>(type: "bigint", nullable: true),
                    State = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    AttemptKeys = table.Column<string>(type: "jsonb", nullable: false),
                    AppliedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    AppliedLocation = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlatformAssistantProposals", x => x.Id);
                    table.CheckConstraint("CK_PlatformAssistantProposals_Kind", "\"Kind\" = 'Action' AND \"ActionId\" IS NOT NULL AND \"ActionVersion\" IS NOT NULL");
                    table.ForeignKey(
                        name: "FK_PlatformAssistantProposals_PlatformAssistantMessages_Conver~",
                        columns: x => new { x.ConversationId, x.MessageId },
                        principalSchema: "platform",
                        principalTable: "PlatformAssistantMessages",
                        principalColumns: new[] { "ConversationId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "PlatformAssistantReports",
                schema: "platform",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ConversationId = table.Column<Guid>(type: "uuid", nullable: false),
                    MessageId = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Dataset = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    DatasetVersion = table.Column<int>(type: "integer", nullable: false),
                    Query = table.Column<string>(type: "jsonb", nullable: false),
                    SubjectUserIds = table.Column<Guid[]>(type: "uuid[]", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlatformAssistantReports", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PlatformAssistantReports_PlatformAssistantMessages_Conversa~",
                        columns: x => new { x.ConversationId, x.MessageId },
                        principalSchema: "platform",
                        principalTable: "PlatformAssistantMessages",
                        principalColumns: new[] { "ConversationId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });

            // La Api corre como mt_app, como en las demás tablas del asistente.
            migrationBuilder.Sql("""GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE platform."PlatformAssistantProposals" TO mt_app;""");
            migrationBuilder.Sql("""GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE platform."PlatformAssistantReports" TO mt_app;""");

            migrationBuilder.CreateIndex(
                name: "IX_PlatformAssistantProposals_ConversationId_Kind",
                schema: "platform",
                table: "PlatformAssistantProposals",
                columns: new[] { "ConversationId", "Kind" },
                filter: "\"State\" = 'New'");

            migrationBuilder.CreateIndex(
                name: "IX_PlatformAssistantProposals_ConversationId_MessageId",
                schema: "platform",
                table: "PlatformAssistantProposals",
                columns: new[] { "ConversationId", "MessageId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PlatformAssistantReports_ConversationId_MessageId",
                schema: "platform",
                table: "PlatformAssistantReports",
                columns: new[] { "ConversationId", "MessageId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            // Lo guardado no existe en el esquema de antes: se niega antes que borrarlo, y antes de cualquier DDL. Son tablas de
            // Plataforma, sin RLS, así que la guarda las ve enteras.
            migrationBuilder.Sql("""LOCK TABLE platform."PlatformAssistantTurns", platform."PlatformAssistantProposals", platform."PlatformAssistantReports" IN ACCESS EXCLUSIVE MODE; DO $$ BEGIN IF EXISTS (SELECT 1 FROM platform."PlatformAssistantProposals") OR EXISTS (SELECT 1 FROM platform."PlatformAssistantReports") OR EXISTS (SELECT 1 FROM platform."PlatformAssistantTurns" WHERE "OfferedActions" IS NOT NULL) THEN RAISE EXCEPTION 'A saved platform proposal, report or offer cannot be represented by the previous schema.'; END IF; END $$;""");

            migrationBuilder.DropTable(
                name: "PlatformAssistantProposals",
                schema: "platform");

            migrationBuilder.DropTable(
                name: "PlatformAssistantReports",
                schema: "platform");

            migrationBuilder.DropColumn(
                name: "OfferedActions",
                schema: "platform",
                table: "PlatformAssistantTurns");
        }
    }
}
