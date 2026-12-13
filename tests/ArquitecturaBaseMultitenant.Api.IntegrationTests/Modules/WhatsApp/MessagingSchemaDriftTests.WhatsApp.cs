using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using Microsoft.Extensions.DependencyInjection;
using Wolverine.Postgresql.Transport;
using Wolverine.Runtime;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Persistence;

public sealed partial class MessagingSchemaDriftTests
{
    static partial void ContributeWhatsAppQueues(List<string> queues)
    {
        queues.Add("whatsapp");
        queues.Add("whatsappassistant");
    }

    [Fact]
    public async Task WhatsApp_assistant_publishers_keep_the_migrated_queue_when_the_host_starts()
    {
        var ct = TestContext.Current.CancellationToken;
        var services = TestFactory.Services;
        var catalog = services.GetRequiredService<QueuedMessageCatalog>();
        Assert.Equal("whatsappassistant", catalog.GetRequired(typeof(RunWhatsAppAssistantTurn)).Queue);
        Assert.Equal("whatsappassistant", catalog.GetRequired(typeof(TranscribeWhatsAppChatAudio)).Queue);
        Assert.Equal("whatsappassistant", catalog.GetRequired(typeof(PrepareWhatsAppFormDocument)).Queue);

        var runtime = services.GetRequiredService<IWolverineRuntime>();
        var transport = Assert.Single(runtime.Options.Transports.OfType<PostgresqlTransport>());
        var endpoint = Assert.Single(transport.Queues, queue => queue.Name == "whatsappassistant");
        Assert.False(endpoint.IsListener);
        await AssertRuntimeMatchesSchemaAsync(services, ["whatsapp", "whatsappassistant"], ct);
    }
}
