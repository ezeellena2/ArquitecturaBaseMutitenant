using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Persistence;

/// <summary>Compara las rutas migradas de PostgreSQL con el catálogo del productor y del receptor de RabbitMQ.</summary>
[Collection(ApiTestGroup.Name)]
public sealed partial class MessagingSchemaDriftTests(ApiFactory factory)
{
    private ApiFactory TestFactory => factory;

    static partial void ContributeAssistantQueues(List<string> queues);

    static partial void ContributeFormsQueues(List<string> queues);

    static partial void ContributeHelpdeskQueues(List<string> queues);

    static partial void ContributeWhatsAppQueues(List<string> queues);

    [Fact]
    public async Task Every_installed_queue_has_a_migrated_route()
    {
        var ct = TestContext.Current.CancellationToken;
        var names = new List<string> { CoreQueueNames.Outbox, CoreQueueNames.Files };
        ContributeAssistantQueues(names);
        ContributeFormsQueues(names);
        ContributeHelpdeskQueues(names);
        ContributeWhatsAppQueues(names);

        var catalog = factory.Services.GetRequiredService<QueuedMessageCatalog>();
        Assert.Equal(names.Order(), catalog.Listeners.Select(listener => listener.QueueName).Order());
        names.Add(QueuesRegistration.WorkQueueName);
        Assert.Equal(names.Order(), catalog.All.Select(entry => entry.Queue).Distinct().Order());

        await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand("SELECT family FROM dispatch.routes", connection);
        await using var reader = await command.ExecuteReaderAsync(ct);
        var routes = new HashSet<string>(StringComparer.Ordinal);
        while (await reader.ReadAsync(ct))
            Assert.True(routes.Add(reader.GetString(0)));
        Assert.Subset(routes, names.ToHashSet(StringComparer.Ordinal));
    }

    /// <summary>
    /// Cada migración reescribe <c>messaging.route_message</c> entera: si dos se cruzan, la segunda borra los mensajes de la
    /// primera y Git no marca ningún choque. Todo pasa en una transacción que se deshace: ningún mensaje llega a RabbitMQ.
    /// </summary>
    [Fact]
    public async Task The_migrated_function_accepts_every_message_of_the_catalog()
    {
        var ct = TestContext.Current.CancellationToken;
        var catalog = factory.Services.GetRequiredService<QueuedMessageCatalog>();
        await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(ct);
        await using var tx = await connection.BeginTransactionAsync(ct);
        await using (var activate = new NpgsqlCommand("""
            INSERT INTO dispatch.dispatch_owner(origin) SELECT 'local' WHERE NOT EXISTS (SELECT 1 FROM dispatch.dispatch_owner);
            UPDATE dispatch.routes SET origin=(SELECT origin FROM dispatch.dispatch_owner), generation=generation+1, rabbit=true WHERE NOT rabbit;
            """, connection, tx))
            await activate.ExecuteNonQueryAsync(ct);

        var rejected = new List<string>();
        foreach (var definition in catalog.All)
        {
            Guid? organization = definition.RunsAsPlatform ? null : Guid.NewGuid();
            await tx.SaveAsync("message", ct);
            await using var send = definition.MessageType == typeof(DeleteStoredFiles) ? ReleasedFile() : Message(definition, organization);
            try
            {
                if (await send.ExecuteScalarAsync(ct) is not true) rejected.Add($"{definition.Identity} ({definition.Queue}): inactive route");
            }
            catch (PostgresException error)
            {
                rejected.Add($"{definition.Identity} ({definition.Queue}): {error.MessageText}");
                await tx.RollbackAsync("message", ct);
            }
        }

        Assert.Empty(rejected);

        NpgsqlCommand Message(QueuedMessageDefinition definition, Guid? organization)
        {
            var send = new NpgsqlCommand("""
                WITH caller AS MATERIALIZED (SELECT set_config('app.tenant_id', coalesce($3::text, ''), true))
                SELECT messaging.route_message($1, $2, $3,
                    convert_to(jsonb_build_object('TenantId', $3, 'BroadcastId', gen_random_uuid())::text, 'UTF8'), interval '0')
                FROM caller WHERE caller IS NOT NULL
                """, connection, tx);
            send.Parameters.AddWithValue(definition.Queue);
            send.Parameters.AddWithValue(definition.Identity);
            send.Parameters.Add(new NpgsqlParameter { Value = (object?)organization ?? DBNull.Value, NpgsqlDbType = NpgsqlDbType.Uuid });
            return send;
        }

        // El borrado de archivos sale por su función, que arma los lotes y exige que el archivo ya esté liberado. Lo que devuelve es
        // lo que no pudo mandar por RabbitMQ.
        NpgsqlCommand ReleasedFile() => new("""
            SET LOCAL app.tenant_id = '';
            INSERT INTO platform."PlatformStoredFiles"
                ("Id", "Use", "StorageKey", "FileName", "MediaType", "ByteLength", "Sha256", "CreatedAtUtc", "ReleasedAtUtc", "CleanupAttempts")
            VALUES ('0193f000-0000-7000-8000-000000000102', 'probe', repeat('a', 32), '\x00', 'application/octet-stream', 1, repeat('a', 64),
                now(), now(), 0);
            SELECT cardinality(messaging.route_files(ARRAY['0193f000-0000-7000-8000-000000000102'::uuid], NULL, interval '0')) = 0;
            """, connection, tx);
    }
}
