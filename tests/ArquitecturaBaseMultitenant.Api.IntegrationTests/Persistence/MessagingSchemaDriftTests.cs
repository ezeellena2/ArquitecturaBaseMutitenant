using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using JasperFx;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Weasel.Core.Migrations;
using Wolverine;
using Wolverine.Postgresql.Transport;
using Wolverine.Runtime;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Persistence;

/// <summary>
/// ADR 0076 §2, §6 y §9 (B5 KAN-439 y B2 KAN-426/KAN-427): comprueba contra la base migrada con <c>db-assert</c>
/// (<see cref="IDatabase.AssertDatabaseMatchesConfigurationAsync"/>) que el esquema <c>messaging</c> y las tablas de la
/// cola <c>work</c> y de las colas dedicadas de los módulos instalados coincidan con lo que espera la versión fijada de
/// Wolverine, con <see cref="AutoCreate.None"/>, <c>LISTEN/NOTIFY</c> activo, descubrimiento convencional apagado y el
/// servicio de Wolverine levantado en <see cref="ApiFactory"/>.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed partial class MessagingSchemaDriftTests(ApiFactory factory)
{
    static partial void ContributeAssistantQueues(List<string> queues);

    static partial void ContributeFormsQueues(List<string> queues);

    [Fact]
    public async Task Migrated_messaging_schema_matches_wolverine_configuration_and_runs_in_api_factory()
    {
        var ct = TestContext.Current.CancellationToken;
        var expectedDedicatedQueues = new List<string>();
        ContributeAssistantQueues(expectedDedicatedQueues);
        ContributeFormsQueues(expectedDedicatedQueues);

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
            Assert.Contains(transport.Queues, queue => queue.Name == dedicatedQueue);
        }

        var database = Assert.IsAssignableFrom<IDatabase>(runtime.Storage);
        await database.AssertDatabaseMatchesConfigurationAsync(ct);
    }
}
