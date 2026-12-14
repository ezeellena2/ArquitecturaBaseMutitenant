namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Persistence;

public sealed partial class BackgroundSchemaGrantsTests
{
    static partial void ContributeWhatsAppMessagingTables(List<string> tables)
    {
        tables.Add("messaging.wolverine_queue_whatsapp");
        tables.Add("messaging.wolverine_queue_whatsapp_scheduled");
        tables.Add("messaging.wolverine_queue_whatsappassistant");
        tables.Add("messaging.wolverine_queue_whatsappassistant_scheduled");
        tables.Add("messaging.wolverine_queue_whatsappinbound");
        tables.Add("messaging.wolverine_queue_whatsappinbound_scheduled");
        tables.Add("messaging.wolverine_queue_whatsapptranscription");
        tables.Add("messaging.wolverine_queue_whatsapptranscription_scheduled");
    }
}
