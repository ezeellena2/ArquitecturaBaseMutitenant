using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FormCatalogContinuity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.AddColumn<byte[]>(
                name: "CaptureRevision",
                schema: "tenant",
                table: "FormCatalogHistoryKeys",
                type: "bytea",
                nullable: true);

            // Los nueve orígenes de K2 y las cuatro barreras de K3. Se fija la revisión de cada trigger,
            // de su función y de los tres extractores. Desactivar y volver a activar cambia xmin aunque
            // el texto final sea idéntico. El cambio de época de xid también invalida la evidencia.
            // tgtype suma ROW (1), BEFORE (2), INSERT (4), DELETE (8) y UPDATE (16).
            migrationBuilder.Sql("""CREATE FUNCTION tenant.catalog_capture_writers() RETURNS text LANGUAGE sql STABLE SET search_path = pg_catalog AS $fn$""" +
                """ WITH expected(tab, name, kind, handler) AS (VALUES""" +
                """ ('FormDefinitions','remember_catalog_use',29,'remember_form_catalog_use'),""" +
                """ ('FormVersions','remember_catalog_use',29,'remember_form_catalog_use'),""" +
                """ ('FormRuleSets','remember_catalog_use',29,'remember_form_catalog_use'),""" +
                """ ('FormSuggestionSets','remember_catalog_use',29,'remember_form_catalog_use'),""" +
                """ ('FormCatalogs','remember_catalog_use',29,'remember_form_catalog_use'),""" +
                """ ('FormAuthoringOutcomes','remember_catalog_use',29,'remember_direct_catalog_use'),""" +
                """ ('FormCatalogs','record_catalog_birth',5,'record_catalog_history_key'),""" +
                """ ('FormCatalogItems','remember_deleted_option',9,'record_catalog_history_key'),""" +
                """ ('FormCatalogUses','lock_catalog_first_use',5,'lock_catalog_first_use'),""" +
                """ ('FormCatalogs','guard_catalog_delete',11,'guard_catalog_delete')""" +
                """ UNION ALL SELECT tab, name, kind, 'remember_direct_catalog_use'""" +
                """ FROM (VALUES ('FormRecordValues'),('FormRecordRowValues'),('FormPersonDataDefinitions')) AS tables(tab)""" +
                """ CROSS JOIN (VALUES ('remember_catalog_insert',5),('remember_catalog_update',17),('remember_catalog_delete',9)) AS actions(name,kind)),""" +
                """ bindings AS (SELECT string_agg(concat_ws(':',t.oid,t.xmin,p.oid,p.xmin),',' ORDER BY t.oid) AS revision""" +
                """ FROM expected e JOIN pg_class c ON c.relname = e.tab AND c.relnamespace = 'tenant'::regnamespace""" +
                """ JOIN pg_trigger t ON t.tgrelid = c.oid AND t.tgname = e.name AND t.tgtype = e.kind AND t.tgenabled IN ('O','A')""" +
                """ JOIN pg_proc p ON p.oid = t.tgfoid AND p.proname = e.handler AND p.pronamespace = c.relnamespace""" +
                """ WHERE c.relrowsecurity AND c.relforcerowsecurity HAVING count(*) = 19),""" +
                """ readers AS (SELECT string_agg(concat_ws(':',p.oid,p.xmin),',' ORDER BY p.oid) AS revision FROM pg_proc p""" +
                """ WHERE p.oid IN (to_regprocedure('tenant.form_catalog_reference_uuid(text)'), to_regprocedure('tenant.form_option_catalog(uuid,uuid)'),""" +
                """ to_regprocedure('tenant.form_used_catalogs(uuid,jsonb)')) HAVING count(*) = 3)""" +
                """ SELECT encode(sha256(convert_to(bindings.revision || '/' || readers.revision,'UTF8')),'hex') FROM bindings, readers $fn$;""");

            // El argumento del trigger pertenece a esta instalación, no lo propone la aplicación. Solo una
            // clave de alta generada dentro de otro trigger puede recibir la revisión. Una restauración
            // directa conserva el valor de origen, que no acredita otra base ni otra instalación.
            migrationBuilder.Sql("""CREATE FUNCTION tenant.catalog_capture_revision() RETURNS bytea LANGUAGE sql STABLE SET search_path = pg_catalog AS $fn$""" +
                """ SELECT sha256(convert_to(concat_ws(':','K5',db.oid,dbid."Generation",t.oid,t.xmin,""" +
                """ (pg_snapshot_xmax(pg_current_snapshot())::text::bigint >> 32),encode(t.tgargs,'hex')),'UTF8'))""" +
                """ FROM pg_trigger t JOIN pg_class c ON c.oid = t.tgrelid CROSS JOIN pg_database db CROSS JOIN platform."CacheTagVersions" dbid""" +
                """ WHERE c.oid = 'tenant."FormCatalogHistoryKeys"'::regclass AND c.relrowsecurity AND c.relforcerowsecurity""" +
                """ AND t.tgname = 'stamp_catalog_birth' AND t.tgenabled IN ('O','A') AND t.tgfoid = to_regprocedure('tenant.stamp_catalog_birth()')""" +
                """ AND t.tgargs = convert_to(tenant.catalog_capture_writers(),'UTF8') || decode('00','hex')""" +
                """ AND db.datname = current_database() AND dbid."Tag" = 'p:database' AND current_setting('session_replication_role') = 'origin' $fn$;""");
            migrationBuilder.Sql("""CREATE FUNCTION tenant.stamp_catalog_birth() RETURNS trigger LANGUAGE plpgsql SET search_path = pg_catalog AS $fn$""" +
                """ BEGIN NEW."CaptureRevision" := tenant.catalog_capture_revision(); RETURN NEW; END $fn$;""");
            migrationBuilder.Sql("""REVOKE ALL ON FUNCTION tenant.stamp_catalog_birth(), tenant.catalog_capture_writers(), tenant.catalog_capture_revision() FROM PUBLIC;""");
            migrationBuilder.Sql("""GRANT EXECUTE ON FUNCTION tenant.catalog_capture_writers(), tenant.catalog_capture_revision() TO mt_app;""");
            migrationBuilder.Sql("""DO $setup$ DECLARE revision text := tenant.catalog_capture_writers(); BEGIN""" +
                """ IF revision IS NULL THEN RAISE EXCEPTION 'Incomplete catalog capture writers'; END IF;""" +
                """ EXECUTE format('CREATE TRIGGER stamp_catalog_birth BEFORE INSERT ON tenant."FormCatalogHistoryKeys" FOR EACH ROW""" +
                """ WHEN (NOT NEW."IsOption" AND pg_trigger_depth() > 0) EXECUTE FUNCTION tenant.stamp_catalog_birth(%L)',revision); END $setup$;""");

            // Esta condición solo restringe la barrera existente. La marca de uso y el aislamiento que
            // controla guard_catalog_delete siguen siendo obligatorios aun con captura local continua.
            migrationBuilder.Sql("""CREATE FUNCTION tenant.guard_catalog_continuity() RETURNS trigger LANGUAGE plpgsql SET search_path = pg_catalog AS $fn$""" +
                """ BEGIN IF NOT EXISTS (SELECT 1 FROM tenant."FormCatalogHistoryKeys" k WHERE k."TenantId" = OLD."TenantId" AND NOT k."IsOption" """ +
                """ AND k."ReferenceId" = OLD."Id" AND k."CatalogId" = OLD."Id" AND k."CaptureRevision" = tenant.catalog_capture_revision())""" +
                """ THEN RAISE EXCEPTION 'Catalog history incomplete' USING ERRCODE = '23514'; END IF; RETURN OLD; END $fn$;""");
            migrationBuilder.Sql("""REVOKE ALL ON FUNCTION tenant.guard_catalog_continuity() FROM PUBLIC;""");
            migrationBuilder.Sql("""CREATE TRIGGER guard_catalog_continuity BEFORE DELETE ON tenant."FormCatalogs" FOR EACH ROW""" +
                """ WHEN (OLD."ProposalState" IS DISTINCT FROM 'Pending') EXECUTE FUNCTION tenant.guard_catalog_continuity();""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.Sql("""LOCK TABLE tenant."FormCatalogHistoryKeys" IN ACCESS EXCLUSIVE MODE;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."FormCatalogHistoryKeys" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""DO $$ BEGIN IF EXISTS (SELECT 1 FROM tenant."FormCatalogHistoryKeys" WHERE "CaptureRevision" IS NOT NULL) THEN RAISE EXCEPTION 'Cannot lose catalog capture revisions'; END IF; END $$;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."FormCatalogHistoryKeys" FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""DROP TRIGGER guard_catalog_continuity ON tenant."FormCatalogs";""");
            migrationBuilder.Sql("""DROP FUNCTION tenant.guard_catalog_continuity();""");
            migrationBuilder.Sql("""DROP TRIGGER stamp_catalog_birth ON tenant."FormCatalogHistoryKeys";""");
            migrationBuilder.Sql("""DROP FUNCTION tenant.stamp_catalog_birth();""");
            migrationBuilder.Sql("""DROP FUNCTION tenant.catalog_capture_revision();""");
            migrationBuilder.Sql("""DROP FUNCTION tenant.catalog_capture_writers();""");

            migrationBuilder.DropColumn(
                name: "CaptureRevision",
                schema: "tenant",
                table: "FormCatalogHistoryKeys");
        }
    }
}
