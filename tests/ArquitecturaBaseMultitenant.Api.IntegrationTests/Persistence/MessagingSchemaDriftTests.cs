using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Persistence;

/// <summary>Compara las rutas migradas de PostgreSQL con el catálogo del productor y del receptor de RabbitMQ.</summary>
[Collection(ApiTestGroup.Name)]
public sealed partial class MessagingSchemaDriftTests(ApiFactory factory)
{
    private ApiFactory TestFactory => factory;

    static partial void ContributeAssistantQueues(List<string> queues);

    static partial void ContributeFormsQueues(List<string> queues);

    static partial void ContributeWhatsAppQueues(List<string> queues);

    [Fact]
    public async Task Every_installed_queue_has_a_migrated_route()
    {
        var ct = TestContext.Current.CancellationToken;
        var names = new List<string> { CoreQueueNames.Outbox, CoreQueueNames.Files };
        ContributeAssistantQueues(names);
        ContributeFormsQueues(names);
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
}
