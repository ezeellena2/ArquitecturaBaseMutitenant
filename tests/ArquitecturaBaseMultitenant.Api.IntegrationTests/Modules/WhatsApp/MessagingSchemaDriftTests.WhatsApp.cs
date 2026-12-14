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
        queues.Add("whatsappinbound");
        queues.Add("whatsapptranscription");
    }

    [Fact]
    public async Task WhatsApp_assistant_publishers_keep_the_migrated_queue_when_the_host_starts()
    {
        var ct = TestContext.Current.CancellationToken;
        var services = TestFactory.Services;
        var catalog = services.GetRequiredService<QueuedMessageCatalog>();
        Assert.Equal("whatsappassistant", catalog.GetRequired(typeof(RunWhatsAppAssistantTurn)).Queue);
        Assert.Equal("whatsappassistant", catalog.GetRequired(typeof(RunWhatsAppAssistantTurns)).Queue);
        Assert.Equal("whatsappassistant", catalog.GetRequired(typeof(TranscribeWhatsAppChatAudio)).Queue);
        // KAN-706: el bot primero; las transcripciones, que tardan minutos y llegan en ráfaga, van en su cola.
        Assert.Equal("whatsapptranscription", catalog.GetRequired(typeof(TranscribeWhatsAppChatAudios)).Queue);
        Assert.Equal("whatsappassistant", catalog.GetRequired(typeof(PrepareWhatsAppFormDocument)).Queue);
        // KAN-695, KAN-696 y KAN-697: lo que espera a Meta no comparte los lugares de work con los demás trabajos.
        Assert.Equal("whatsappinbound", catalog.GetRequired(typeof(DrainWhatsAppInbound)).Queue);
        Assert.Equal("whatsapp", catalog.GetRequired(typeof(TriggerWhatsAppBroadcast)).Queue);
        Assert.Equal("whatsapp", catalog.GetRequired(typeof(CheckWhatsAppFlowDeprecation)).Queue);

        var runtime = services.GetRequiredService<IWolverineRuntime>();
        var transport = Assert.Single(runtime.Options.Transports.OfType<PostgresqlTransport>());
        var endpoint = Assert.Single(transport.Queues, queue => queue.Name == "whatsappassistant");
        Assert.False(endpoint.IsListener);
        Assert.False(Assert.Single(transport.Queues, queue => queue.Name == "whatsappinbound").IsListener);
        Assert.False(Assert.Single(transport.Queues, queue => queue.Name == "whatsapptranscription").IsListener);
        await AssertRuntimeMatchesSchemaAsync(services, ["whatsapp", "whatsappassistant", "whatsappinbound", "whatsapptranscription"], ct);
    }
}
