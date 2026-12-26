using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Lo que tiene que pasar dentro de semanas espera en PostgreSQL y sale hacia RabbitMQ recién un día antes, con su fecha exacta: si en
    /// el medio se pierde la cola, no se pierde nada. El publicador ya duerme hasta la próxima fecha de <c>retry_at</c>, así que no suma
    /// consultas, y la versión anterior lo respeta igual. Al volver atrás, lo retenido sale en la suya. El mismo aviso para la misma fecha se
    /// guarda una sola vez: quien recupera al arrancar puede volver a pedirlo sin juntar copias.
    /// </summary>
    public partial class HoldDistantDeliveries : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            // La fecha de dos pedidos iguales difiere solo en lo que difieren los relojes. El rastro del pedido HTTP no cuenta como contenido.
            migrationBuilder.Sql("""
                CREATE FUNCTION dispatch.hold_distant_delivery() RETURNS trigger LANGUAGE plpgsql SET search_path = pg_catalog AS $$
                BEGIN
                    NEW.retry_at := NEW.delivery_at - interval '1 day';
                    IF NEW.effect_key = NEW.event_id AND EXISTS (
                        SELECT 1 FROM dispatch.dispatch_events held
                        WHERE held.origin = NEW.origin AND held.published_at IS NULL AND NOT held.quarantined
                          AND held.retry_at BETWEEN NEW.retry_at - interval '5 seconds' AND NEW.retry_at + interval '5 seconds'
                          AND held.effect_key = held.event_id AND held.queue = NEW.queue
                          AND held.contract = NEW.contract AND held.contract_version = NEW.contract_version
                          AND held.tenant_id IS NOT DISTINCT FROM NEW.tenant_id AND held.route_generation IS NOT DISTINCT FROM NEW.route_generation
                          AND convert_from(held.payload, 'UTF8')::jsonb - '$traceparent' = convert_from(NEW.payload, 'UTF8')::jsonb - '$traceparent')
                    THEN RETURN NULL; END IF;
                    RETURN NEW;
                END $$;
                """);
            migrationBuilder.Sql("REVOKE ALL ON FUNCTION dispatch.hold_distant_delivery() FROM PUBLIC, mt_app;");
            migrationBuilder.Sql("CREATE TRIGGER dispatch_held BEFORE INSERT ON dispatch.dispatch_events FOR EACH ROW " +
                "WHEN (NEW.published_at IS NULL AND NOT NEW.quarantined AND NEW.retry_at IS NULL AND NEW.delivery_at>NEW.inserted_at+interval '1 day') " +
                "EXECUTE FUNCTION dispatch.hold_distant_delivery();");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("DROP TRIGGER dispatch_held ON dispatch.dispatch_events;");
            migrationBuilder.Sql("DROP FUNCTION dispatch.hold_distant_delivery();");
        }
    }
}
