namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Persistence;

public sealed partial class MessagingSchemaDriftTests
{
    static partial void ContributeWhatsAppQueues(List<string> queues)
    {
        queues.Add("whatsapp");
        queues.Add("whatsappassistant");
    }
}
