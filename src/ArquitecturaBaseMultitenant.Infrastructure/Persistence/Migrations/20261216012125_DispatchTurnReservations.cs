using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DispatchTurnReservations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("CREATE TABLE dispatch.turn_reservations ( " +
                "  contract text NOT NULL, tenant_key uuid NOT NULL, lane integer NOT NULL, " +
                "  turn_id uuid NOT NULL, due_at timestamptz NOT NULL, expires_at timestamptz NOT NULL, " +
                "  PRIMARY KEY(contract,tenant_key,lane));");
            migrationBuilder.Sql("REVOKE ALL ON dispatch.turn_reservations FROM PUBLIC,mt_app;");
            migrationBuilder.Sql("CREATE FUNCTION messaging.hold_turn(family_name text, identity_name text, scope_id uuid, lane_id integer, token uuid, operation text, delay interval, ttl interval) " +
                "RETURNS boolean LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $$ " +
                "DECLARE key_id uuid := coalesce(scope_id,'00000000-0000-0000-0000-000000000000'::uuid); active boolean; instant timestamptz; " +
                "BEGIN " +
                "  SELECT origin IS NOT NULL INTO STRICT active FROM dispatch.routes WHERE family=family_name FOR SHARE; " +
                "  IF NOT active THEN RETURN NULL; END IF; " +
                "  IF identity_name IS NULL OR NOT (CASE family_name " +
                "      WHEN 'forms' THEN identity_name='forms.execute-action' " +
                "      WHEN 'whatsapp' THEN identity_name IN ('whatsapp.download-chat-media','whatsapp.copy-form-action-notices') " +
                "      WHEN 'whatsappassistant' THEN identity_name='whatsapp.run-assistant-turns' " +
                "      WHEN 'whatsapptranscription' THEN identity_name='whatsapp.transcribe-chat-audios' " +
                "      ELSE false END) " +
                "    OR scope_id IS DISTINCT FROM nullif(current_setting('app.tenant_id',true),'')::uuid " +
                "    OR scope_id='00000000-0000-0000-0000-000000000000'::uuid " +
                "    OR token IS NULL OR lane_id IS NULL OR lane_id<0 OR lane_id>(CASE WHEN identity_name='whatsapp.run-assistant-turns' THEN 3 ELSE 0 END) " +
                "  THEN RAISE EXCEPTION 'Invalid turn scope'; END IF; " +
                "  IF operation='release' THEN " +
                "    DELETE FROM dispatch.turn_reservations WHERE contract=identity_name AND tenant_key=key_id AND lane=lane_id AND turn_id=token; " +
                "    RETURN FOUND; " +
                "  END IF; " +
                "  IF operation IS NULL OR operation NOT IN ('enqueue','consume') OR delay IS NULL OR delay<interval '0' OR ttl IS NULL OR ttl<=delay " +
                "  THEN RAISE EXCEPTION 'Invalid turn duration'; END IF; " +
                "  instant := clock_timestamp(); " +
                "  INSERT INTO dispatch.turn_reservations AS m(contract,tenant_key,lane,turn_id,due_at,expires_at) " +
                "    VALUES(identity_name,key_id,lane_id,token,instant+delay,instant+ttl) " +
                "    ON CONFLICT(contract,tenant_key,lane) DO UPDATE SET turn_id=excluded.turn_id,due_at=excluded.due_at,expires_at=excluded.expires_at " +
                "    WHERE m.turn_id=token OR m.expires_at<=clock_timestamp() OR (operation='enqueue' AND m.due_at>excluded.due_at); " +
                "  RETURN FOUND; " +
                "END $$;");
            migrationBuilder.Sql("REVOKE ALL ON FUNCTION messaging.hold_turn(text,text,uuid,integer,uuid,text,interval,interval) FROM PUBLIC;");
            migrationBuilder.Sql("GRANT EXECUTE ON FUNCTION messaging.hold_turn(text,text,uuid,integer,uuid,text,interval,interval) TO mt_app;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("LOCK TABLE dispatch.routes, dispatch.turn_reservations IN ACCESS EXCLUSIVE MODE;");
            migrationBuilder.Sql("DO $$ BEGIN IF EXISTS(SELECT FROM dispatch.routes WHERE family IN ('forms','whatsapp','whatsappassistant','whatsapptranscription') AND origin IS NOT NULL) OR EXISTS(SELECT FROM dispatch.turn_reservations) THEN RAISE EXCEPTION 'Cannot remove migrated turn reservations'; END IF; END $$;");
            migrationBuilder.Sql("DROP FUNCTION messaging.hold_turn(text,text,uuid,integer,uuid,text,interval,interval);");
            migrationBuilder.Sql("DROP TABLE dispatch.turn_reservations;");
        }
    }
}
