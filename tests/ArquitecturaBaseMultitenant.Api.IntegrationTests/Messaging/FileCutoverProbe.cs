using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Messaging;

/// <summary>Productor candidato de M2.1. La función y la barrera solo existen en la base descartable.</summary>
internal sealed class FileCutoverProbe(ApplicationDbContext db, ITenantContext tenant, IMessageQueue wolverine)
{
    internal async Task SendAsync(DeleteStoredFiles message, TimeSpan delay, CancellationToken ct)
    {
        db.RequireTransaction();
        ArgumentOutOfRangeException.ThrowIfLessThan(delay, TimeSpan.Zero);
        if (tenant.TenantId != message.TenantId) throw new InvalidOperationException("Wrong organization.");

        var ids = message.FileIds.ToArray();
        var rabbit = await db.Database.SqlQuery<bool>($"""
            SELECT messaging.route_files({ids}, {message.TenantId}::uuid, {delay}) AS "Value"
            """).SingleAsync(ct);
        if (!rabbit) await wolverine.SendAsync(message, delay, ct);
    }

    internal const string Install = """
        INSERT INTO dispatch.dispatch_owner(origin) VALUES ('local');
        CREATE TABLE dispatch.routes(family text PRIMARY KEY, generation bigint NOT NULL, rabbit boolean NOT NULL);
        INSERT INTO dispatch.routes VALUES ('files',1,false);
        CREATE TABLE dispatch.observed(file_id uuid PRIMARY KEY, generation bigint NOT NULL);
        CREATE FUNCTION messaging.route_files(ids uuid[], scope_id uuid, delay interval)
        RETURNS boolean LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $$
        DECLARE route dispatch.routes%ROWTYPE;
        BEGIN
          IF scope_id IS DISTINCT FROM nullif(current_setting('app.tenant_id', true),'')::uuid
             OR cardinality(ids) IS DISTINCT FROM 1 OR ids[1] IS NULL OR delay < interval '0' THEN
            RAISE EXCEPTION 'Invalid probe';
          END IF;
          SELECT * INTO STRICT route FROM dispatch.routes WHERE family='files' FOR SHARE;
          INSERT INTO dispatch.observed VALUES (ids[1],route.generation);
          IF route.rabbit THEN
            INSERT INTO dispatch.dispatch_events(event_id,origin,effect_key,revision,contract,contract_version,
                                                 queue,payload,tenant_id,delivery_at)
            VALUES (gen_random_uuid(),'local',ids[1],1,'files.delete-stored-files',1,'files',
                    convert_to(jsonb_build_object('TenantId',scope_id,'FileIds',ids)::text,'UTF8'),
                    scope_id,clock_timestamp()+delay);
          END IF;
          RETURN route.rabbit;
        END $$;
        REVOKE ALL ON FUNCTION messaging.route_files(uuid[],uuid,interval) FROM PUBLIC;
        GRANT EXECUTE ON FUNCTION messaging.route_files(uuid[],uuid,interval) TO mt_app;
        """;
}
