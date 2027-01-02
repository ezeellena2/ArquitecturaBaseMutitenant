using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Precios que no se editan, la única prueba gratis de cada organización y las excepciones de sus topes, con los dos plazos de Plataforma.
    /// Solo agrega: la versión anterior sigue leyendo la oferta y los derechos como hasta ahora.
    /// </summary>
    public partial class ModulePricesTrialsAndLimits : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.AddColumn<int>(
                name: "ModulePriceNoticeDays",
                schema: "platform",
                table: "PlatformSettings",
                type: "integer",
                nullable: false,
                defaultValue: 30);

            migrationBuilder.AddColumn<int>(
                name: "ModuleTrialDays",
                schema: "platform",
                table: "PlatformSettings",
                type: "integer",
                nullable: false,
                defaultValue: 14);

            migrationBuilder.AddColumn<bool>(
                name: "AllowsRequest",
                schema: "platform",
                table: "ModuleOffers",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "AllowsTrial",
                schema: "platform",
                table: "ModuleOffers",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "ModulePrices",
                schema: "platform",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    FeatureKey = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Currency = table.Column<string>(type: "character(3)", nullable: false),
                    Interval = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    StartsOn = table.Column<DateOnly>(type: "date", nullable: false),
                    TimeZoneId = table.Column<string>(type: "text", nullable: false),
                    StartsAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Limits = table.Column<string>(type: "jsonb", nullable: false),
                    NoticeDays = table.Column<int>(type: "integer", nullable: false),
                    NoticeDueAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    TermsRevision = table.Column<long>(type: "bigint", nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ModifiedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ModulePrices", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ModulePrices_Currencies_Currency",
                        column: x => x.Currency,
                        principalSchema: "platform",
                        principalTable: "Currencies",
                        principalColumn: "Code",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ModulePrices_TimeZones_TimeZoneId",
                        column: x => x.TimeZoneId,
                        principalSchema: "platform",
                        principalTable: "TimeZones",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ModuleTrials",
                schema: "platform",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    FeatureKey = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    StartedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Days = table.Column<int>(type: "integer", nullable: false),
                    TimeZoneId = table.Column<string>(type: "text", nullable: false),
                    EndsOn = table.Column<DateOnly>(type: "date", nullable: false),
                    EndsAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    StartedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ModuleTrials", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ModuleTrials_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ModuleTrials_TimeZones_TimeZoneId",
                        column: x => x.TimeZoneId,
                        principalSchema: "platform",
                        principalTable: "TimeZones",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "TenantLimitOverrides",
                schema: "platform",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    LimitKey = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Value = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    Currency = table.Column<string>(type: "character(3)", nullable: true),
                    ExpiresOn = table.Column<DateOnly>(type: "date", nullable: true),
                    ExpiresAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ModifiedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TenantLimitOverrides", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TenantLimitOverrides_Currencies_Currency",
                        column: x => x.Currency,
                        principalSchema: "platform",
                        principalTable: "Currencies",
                        principalColumn: "Code",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TenantLimitOverrides_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ModulePrices_Currency",
                schema: "platform",
                table: "ModulePrices",
                column: "Currency");

            migrationBuilder.CreateIndex(
                name: "IX_ModulePrices_FeatureKey_StartsAtUtc",
                schema: "platform",
                table: "ModulePrices",
                columns: new[] { "FeatureKey", "StartsAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_ModulePrices_FeatureKey_StartsOn",
                schema: "platform",
                table: "ModulePrices",
                columns: new[] { "FeatureKey", "StartsOn" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ModulePrices_TimeZoneId",
                schema: "platform",
                table: "ModulePrices",
                column: "TimeZoneId");

            migrationBuilder.CreateIndex(
                name: "IX_ModuleTrials_TenantId_FeatureKey",
                schema: "platform",
                table: "ModuleTrials",
                columns: new[] { "TenantId", "FeatureKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ModuleTrials_TimeZoneId",
                schema: "platform",
                table: "ModuleTrials",
                column: "TimeZoneId");

            migrationBuilder.CreateIndex(
                name: "IX_TenantLimitOverrides_Currency",
                schema: "platform",
                table: "TenantLimitOverrides",
                column: "Currency");

            migrationBuilder.CreateIndex(
                name: "IX_TenantLimitOverrides_TenantId_LimitKey",
                schema: "platform",
                table: "TenantLimitOverrides",
                columns: new[] { "TenantId", "LimitKey" },
                unique: true);

            migrationBuilder.Sql("GRANT SELECT, INSERT, UPDATE, DELETE ON platform.\"ModulePrices\" TO mt_app;");
            migrationBuilder.Sql("GRANT SELECT, INSERT, UPDATE, DELETE ON platform.\"ModuleTrials\" TO mt_app;");
            migrationBuilder.Sql("GRANT SELECT, INSERT, UPDATE, DELETE ON platform.\"TenantLimitOverrides\" TO mt_app;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            // Un precio publicado, una prueba usada o una excepción no se pueden rehacer: con datos, no vuelve atrás.
            migrationBuilder.Sql("LOCK TABLE platform.\"ModulePrices\", platform.\"ModuleTrials\", platform.\"TenantLimitOverrides\" IN ACCESS EXCLUSIVE MODE;");
            migrationBuilder.Sql("DO $$ BEGIN IF EXISTS (SELECT 1 FROM platform.\"ModulePrices\") OR EXISTS (SELECT 1 FROM platform.\"ModuleTrials\") OR EXISTS (SELECT 1 FROM platform.\"TenantLimitOverrides\") THEN RAISE EXCEPTION 'ModulePricesTrialsAndLimits has commercial data'; END IF; END $$;");

            migrationBuilder.DropTable(
                name: "ModulePrices",
                schema: "platform");

            migrationBuilder.DropTable(
                name: "ModuleTrials",
                schema: "platform");

            migrationBuilder.DropTable(
                name: "TenantLimitOverrides",
                schema: "platform");

            migrationBuilder.DropColumn(
                name: "ModulePriceNoticeDays",
                schema: "platform",
                table: "PlatformSettings");

            migrationBuilder.DropColumn(
                name: "ModuleTrialDays",
                schema: "platform",
                table: "PlatformSettings");

            migrationBuilder.DropColumn(
                name: "AllowsRequest",
                schema: "platform",
                table: "ModuleOffers");

            migrationBuilder.DropColumn(
                name: "AllowsTrial",
                schema: "platform",
                table: "ModuleOffers");
        }
    }
}
