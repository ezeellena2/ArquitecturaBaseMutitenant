namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Persistence;

public sealed partial class BackgroundSchemaGrantsTests
{
    static partial void ContributeAssistantMessagingTables(List<string> tables)
    {
        tables.Add("messaging.wolverine_queue_assistant");
        tables.Add("messaging.wolverine_queue_assistant_scheduled");
    }
}
