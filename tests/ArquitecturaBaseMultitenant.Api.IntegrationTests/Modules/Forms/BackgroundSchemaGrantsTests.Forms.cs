namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Persistence;

public sealed partial class BackgroundSchemaGrantsTests
{
    static partial void ContributeFormsMessagingTables(List<string> tables)
    {
        tables.Add("messaging.wolverine_queue_forms");
        tables.Add("messaging.wolverine_queue_forms_scheduled");
    }
}
