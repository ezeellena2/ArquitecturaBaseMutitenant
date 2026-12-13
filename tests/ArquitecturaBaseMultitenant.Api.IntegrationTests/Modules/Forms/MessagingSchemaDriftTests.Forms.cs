namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Persistence;

public sealed partial class MessagingSchemaDriftTests
{
    static partial void ContributeFormsQueues(List<string> queues)
    {
        queues.Add("forms");
        queues.Add("formpublications");
    }
}
