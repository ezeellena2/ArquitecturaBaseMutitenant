using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;

/// <summary>
/// Vacía los sobres de Wolverine (entrada, salida, muertos y todas las colas con sus agendas) de una base de prueba. Las bajadas
/// de <c>MessagingSchema</c> y <c>DedicatedQueues</c> se niegan con sobres guardados, y un host de prueba los deja con cualquier
/// señal o mensaje durable (la entrada de WhatsApp, un formulario, un turno); una prueba que baja más allá de esas migraciones
/// los vacía antes, como vacía sus propios datos.
/// </summary>
internal static class MessagingEnvelopes
{
    internal static async Task ClearAsync(string adminConnectionString, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(adminConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand("""
            DO $$
            DECLARE envelope_table text;
            BEGIN
                FOR envelope_table IN
                    SELECT tablename FROM pg_catalog.pg_tables
                    WHERE schemaname = 'messaging'
                      AND (tablename LIKE 'wolverine\_queue\_%'
                        OR tablename IN ('wolverine_incoming_envelopes', 'wolverine_outgoing_envelopes', 'wolverine_dead_letters'))
                LOOP
                    EXECUTE format('DELETE FROM messaging.%I', envelope_table);
                END LOOP;
            END $$;
            """, connection);
        await command.ExecuteNonQueryAsync(ct);
    }
}
