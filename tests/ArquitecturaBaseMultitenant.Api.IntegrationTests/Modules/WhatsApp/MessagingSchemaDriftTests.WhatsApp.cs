using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using Microsoft.Extensions.DependencyInjection;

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
    public void WhatsApp_assistant_publishers_keep_the_migrated_queue_when_the_host_starts()
    {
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
    }
}
