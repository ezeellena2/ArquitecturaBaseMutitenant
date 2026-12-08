namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Persistence;

public sealed partial class MessagingSchemaDriftTests
{
    static partial void ContributeAssistantQueues(List<string> queues) =>
        queues.Add("assistant");
}
