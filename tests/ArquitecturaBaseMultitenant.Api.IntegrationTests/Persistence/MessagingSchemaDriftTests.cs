using System.Globalization;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using JasperFx;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;
using Weasel.Core;
using Weasel.Postgresql.Tables;
using Wolverine;
using Wolverine.Postgresql.Transport;
using Wolverine.RDBMS;
using Wolverine.Runtime;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Persistence;

/// <summary>
/// ADR 0076 §2, §6 y §9. Comprueba con el mismo comparador que <c>db-assert</c> que el esquema migrado
/// coincida con la configuración activa de Wolverine y con el índice que usa el muestreo de la cola de muertos.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed partial class MessagingSchemaDriftTests(ApiFactory factory)
{
    private ApiFactory TestFactory => factory;

    static partial void ContributeAssistantQueues(List<string> queues);

    static partial void ContributeFormsQueues(List<string> queues);

    static partial void ContributeWhatsAppQueues(List<string> queues);

    [Fact]
    public async Task Migrated_messaging_schema_matches_wolverine_configuration_and_runs_in_api_factory()
    {
        var ct = TestContext.Current.CancellationToken;
        // Las colas del núcleo para lo que espera a un proveedor (KAN-694 y KAN-698), además de work.
        var expectedDedicatedQueues = new List<string> { CoreQueueNames.Outbox, CoreQueueNames.Files };
        ContributeAssistantQueues(expectedDedicatedQueues);
        ContributeFormsQueues(expectedDedicatedQueues);
        ContributeWhatsAppQueues(expectedDedicatedQueues);

        var declaredInFactory = factory.Services.GetRequiredService<QueuedMessageCatalog>()
            .Listeners
            .Select(listener => listener.QueueName)
            .ToHashSet(StringComparer.Ordinal);
        var missingQueues = expectedDedicatedQueues
            .Where(queue => !declaredInFactory.Contains(queue))
            .ToArray();

        if (missingQueues.Length == 0)
        {
            await AssertRuntimeMatchesSchemaAsync(factory.Services, expectedDedicatedQueues, ct);
            return;
        }

        // Comprueba también que ApiFactory ya levanta Wolverine en su host compartido.
        Assert.Contains(factory.Services.GetServices<IHostedService>(), service =>
            service.GetType().Namespace?.StartsWith("Wolverine", StringComparison.Ordinal) == true);

        await using var hostWithDedicatedQueues = factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                foreach (var queue in missingQueues)
                {
                    services.AddQueuedMessageListener(queue, 1);
                }
            }));

        await AssertRuntimeMatchesSchemaAsync(hostWithDedicatedQueues.Services, expectedDedicatedQueues, ct);
    }

    private static async Task AssertRuntimeMatchesSchemaAsync(
        IServiceProvider services,
        IReadOnlyList<string> expectedDedicatedQueues,
        CancellationToken ct)
    {
        var runtime = services.GetRequiredService<IWolverineRuntime>();

        Assert.Equal(QueuesRegistration.ServiceName, runtime.Options.ServiceName);
        Assert.Equal(AutoCreate.None, runtime.Options.AutoBuildMessageStorageOnStartup);
        Assert.Equal(DurabilityMode.Solo, runtime.Options.Durability.Mode);

        var hostedServices = services.GetServices<IHostedService>();
        Assert.Contains(hostedServices, service =>
            service.GetType().Namespace?.StartsWith("Wolverine", StringComparison.Ordinal) == true);

        var transport = Assert.Single(runtime.Options.Transports.OfType<PostgresqlTransport>());
        Assert.Equal(QueuesRegistration.SchemaName, transport.TransportSchemaName);
        Assert.Equal(QueuesRegistration.SchemaName, transport.MessageStorageSchemaName);
        Assert.True(transport.EnableQueueNotifications);
        Assert.Contains(transport.Queues, queue => queue.Name == QueuesRegistration.WorkQueueName);
        foreach (var dedicatedQueue in expectedDedicatedQueues)
        {
            var physicalName = transport.MaybeCorrectName(dedicatedQueue);
            Assert.Contains(transport.Queues, queue => queue.Name == physicalName && queue.EndpointName == dedicatedQueue);
        }

        var storage = Assert.IsAssignableFrom<MessageDatabase<NpgsqlConnection>>(runtime.Storage);
        var expectedObjects = storage.AllObjects().ToArray();
        var deadLetters = Assert.Single(expectedObjects.OfType<Table>(), table =>
            table.Identifier.Schema == QueuesRegistration.SchemaName && table.Identifier.Name == "wolverine_dead_letters");
        // El índice de la aplicación forma parte de la expectativa; cualquier otra diferencia sigue fallando.
        deadLetters.Indexes.Add(new IndexDefinition("idx_wolverine_dead_letters_failed_at")
        {
            Columns = ["failed_at"],
            Predicate = "(failed_at IS NOT NULL)",
        });

        await using var connection = storage.CreateConnection();
        await connection.OpenAsync(ct);
        var migration = await SchemaMigration.DetermineAsync(connection, storage.Migrator, ct, expectedObjects);
        if (migration.Difference != SchemaPatchDifference.None)
        {
            using var patch = new StringWriter(CultureInfo.InvariantCulture);
            migration.WriteAllUpdates(patch, storage.Migrator, AutoCreate.All);
            Assert.Fail($"El esquema migrado de Wolverine difiere de la expectativa ({migration.Difference}).{Environment.NewLine}{patch}");
        }
    }
}
