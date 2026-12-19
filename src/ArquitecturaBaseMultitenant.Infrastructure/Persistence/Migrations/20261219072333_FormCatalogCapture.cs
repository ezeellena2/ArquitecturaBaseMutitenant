using System;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FormCatalogCapture : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");

            migrationBuilder.CreateTable(
                name: "FormCatalogHistoryKeys",
                schema: "tenant",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    IsOption = table.Column<bool>(type: "boolean", nullable: false),
                    ReferenceId = table.Column<Guid>(type: "uuid", nullable: false),
                    CatalogId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FormCatalogHistoryKeys", x => new { x.TenantId, x.IsOption, x.ReferenceId });
                    table.ForeignKey(
                        name: "FK_FormCatalogHistoryKeys_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });
            migrationBuilder.EnableTenantRls("tenant", "FormCatalogHistoryKeys");
            migrationBuilder.PreventUpdateDelete("tenant", "FormCatalogHistoryKeys");
            // Privilegios de tabla append-only. La política restrictiva impide que mt_app acredite altas
            // directamente. El trigger escribe como dueño y sigue sujeto a la RLS forzada de organización.
            migrationBuilder.Sql("""GRANT SELECT, INSERT ON TABLE tenant."FormCatalogHistoryKeys" TO mt_app;""");
            migrationBuilder.Sql("""CREATE POLICY catalog_history_trigger_only ON tenant."FormCatalogHistoryKeys" AS RESTRICTIVE FOR INSERT TO mt_app WITH CHECK (false);""");

            // Solo los triggers pueden acreditar un alta. No inferirla por fecha ni al editar una fila anterior.
            // Registrar la opción al retirarla evita duplicar el catálogo entero y conserva su dueño tras la cascada.
            // Una restauración del dueño de la base repone las claves originales con app.catalog_history_restore local
            // a su transacción: el alta copiada no se acredita ni se duplica. Omitir un alta solo deja el catálogo sin
            // cobertura (falla cerrado). La API no puede activarlo y el dueño de una opción retirada se registra siempre.
            migrationBuilder.Sql("""CREATE FUNCTION tenant.record_catalog_history_key() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $fn$""" +
                """ BEGIN IF TG_TABLE_NAME = 'FormCatalogs' THEN""" +
                """ IF current_setting('app.catalog_history_restore', true) = 'on' AND session_user <> 'mt_app' THEN RETURN NULL; END IF;""" +
                """ INSERT INTO tenant."FormCatalogHistoryKeys" ("TenantId", "IsOption", "ReferenceId", "CatalogId") VALUES (NEW."TenantId", false, NEW."Id", NEW."Id");""" +
                """ ELSE INSERT INTO tenant."FormCatalogHistoryKeys" ("TenantId", "IsOption", "ReferenceId", "CatalogId") VALUES (OLD."TenantId", true, OLD."Id", OLD."CatalogId");""" +
                """ END IF; RETURN NULL; END $fn$;""");
            migrationBuilder.Sql("""REVOKE ALL ON FUNCTION tenant.record_catalog_history_key() FROM PUBLIC, mt_app;""");
            migrationBuilder.Sql("""CREATE TRIGGER record_catalog_birth AFTER INSERT ON tenant."FormCatalogs" FOR EACH ROW EXECUTE FUNCTION tenant.record_catalog_history_key();""");
            migrationBuilder.Sql("""CREATE TRIGGER remember_deleted_option AFTER DELETE ON tenant."FormCatalogItems" FOR EACH ROW EXECUTE FUNCTION tenant.record_catalog_history_key();""");

            migrationBuilder.Sql("""CREATE OR REPLACE FUNCTION tenant.form_option_catalog(org uuid, choice uuid) RETURNS uuid LANGUAGE sql STABLE STRICT AS $fn$""" +
                """ SELECT coalesce((SELECT "CatalogId" FROM tenant."FormCatalogItems" WHERE "TenantId" = org AND "Id" = choice),""" +
                """ (SELECT "CatalogId" FROM tenant."FormCatalogHistoryKeys" WHERE "TenantId" = org AND "IsOption" AND "ReferenceId" = choice)) $fn$;""");

            // Los escritores anteriores no toman todos los advisory locks de la API. Solo la primera marca
            // necesita proteger la fila contra DELETE. Las siguientes chocan con la PK y no disparan AFTER INSERT.
            migrationBuilder.Sql("""CREATE FUNCTION tenant.lock_catalog_first_use() RETURNS trigger LANGUAGE plpgsql AS $fn$""" +
                """ BEGIN IF EXISTS (SELECT 1 FROM tenant."FormCatalogHistoryKeys" WHERE "TenantId" = NEW."TenantId" AND NOT "IsOption" AND "ReferenceId" = NEW."CatalogId") THEN""" +
                """ PERFORM 1 FROM tenant."FormCatalogs" WHERE "TenantId" = NEW."TenantId" AND "Id" = NEW."CatalogId" LIMIT 1 FOR KEY SHARE;""" +
                """ IF NOT FOUND THEN RAISE EXCEPTION 'Catalog no longer available' USING ERRCODE = '23503'; END IF;""" +
                """ END IF; RETURN NULL; END $fn$;""");
            migrationBuilder.Sql("""CREATE TRIGGER lock_catalog_first_use AFTER INSERT ON tenant."FormCatalogUses" FOR EACH ROW EXECUTE FUNCTION tenant.lock_catalog_first_use();""");

            // Con READ COMMITTED la función VOLATILE relee tras esperar el bloqueo de la fila. El descarte de
            // propuestas pendientes conserva su recorrido. Esta barrera no otorga permiso para borrar desde la API.
            migrationBuilder.Sql("""CREATE FUNCTION tenant.guard_catalog_delete() RETURNS trigger LANGUAGE plpgsql VOLATILE AS $fn$""" +
                """ BEGIN IF OLD."ProposalState" = 'Pending' THEN RETURN OLD; END IF;""" +
                """ IF current_setting('transaction_isolation') <> 'read committed' OR OLD."Source" NOT IN ('Manual', 'Members', 'Contacts')""" +
                """ OR NOT EXISTS (SELECT 1 FROM tenant."FormCatalogHistoryKeys" WHERE "TenantId" = OLD."TenantId" AND NOT "IsOption" AND "ReferenceId" = OLD."Id")""" +
                """ OR EXISTS (SELECT 1 FROM tenant."FormCatalogUses" WHERE "TenantId" = OLD."TenantId" AND "CatalogId" = OLD."Id")""" +
                """ THEN RAISE EXCEPTION 'Catalog deletion blocked' USING ERRCODE = '23514'; END IF; RETURN OLD; END $fn$;""");
            migrationBuilder.Sql("""CREATE TRIGGER guard_catalog_delete BEFORE DELETE ON tenant."FormCatalogs" FOR EACH ROW EXECUTE FUNCTION tenant.guard_catalog_delete();""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.Sql("""LOCK TABLE tenant."FormCatalogHistoryKeys" IN ACCESS EXCLUSIVE MODE;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."FormCatalogHistoryKeys" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""DO $$ BEGIN IF EXISTS (SELECT 1 FROM tenant."FormCatalogHistoryKeys") THEN RAISE EXCEPTION 'Cannot lose catalog capture history'; END IF; END $$;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."FormCatalogHistoryKeys" FORCE ROW LEVEL SECURITY;""");

            migrationBuilder.Sql("""DROP TRIGGER guard_catalog_delete ON tenant."FormCatalogs";""");
            migrationBuilder.Sql("""DROP FUNCTION tenant.guard_catalog_delete();""");
            migrationBuilder.Sql("""DROP TRIGGER lock_catalog_first_use ON tenant."FormCatalogUses";""");
            migrationBuilder.Sql("""DROP FUNCTION tenant.lock_catalog_first_use();""");
            migrationBuilder.Sql("""CREATE OR REPLACE FUNCTION tenant.form_option_catalog(org uuid, choice uuid) RETURNS uuid LANGUAGE sql STABLE STRICT AS $fn$""" +
                """ SELECT "CatalogId" FROM tenant."FormCatalogItems" WHERE "TenantId" = org AND "Id" = choice $fn$;""");
            migrationBuilder.Sql("""DROP TRIGGER remember_deleted_option ON tenant."FormCatalogItems";""");
            migrationBuilder.Sql("""DROP TRIGGER record_catalog_birth ON tenant."FormCatalogs";""");
            migrationBuilder.Sql("""DROP FUNCTION tenant.record_catalog_history_key();""");

            migrationBuilder.DropTable(
                name: "FormCatalogHistoryKeys",
                schema: "tenant");
        }
    }
}
