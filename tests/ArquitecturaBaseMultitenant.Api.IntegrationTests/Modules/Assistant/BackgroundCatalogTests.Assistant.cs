using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Retention;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Hosting;

/// <summary>Trabajos recurrentes y mensajes durables aportados por el módulo Asistente (KAN-398).</summary>
public sealed partial class BackgroundCatalogTests
{
    static partial void ContributeAssistantCatalog(
        List<ExpectedScheduledJob> jobs,
        List<ExpectedQueuedMessage> messages)
    {
        jobs.Add(new(AssistantBudgetAlertJob.Id, AssistantBudgetAlertJob.Cron, typeof(AssistantBudgetAlertJob)));
        jobs.Add(new(AssistantRetentionJob.Id, AssistantRetentionJob.Cron, typeof(AssistantRetentionJob)));
        jobs.Add(new(AssistantSnapshotRetentionJob.Id, AssistantSnapshotRetentionJob.Cron, typeof(AssistantSnapshotRetentionJob)));
        jobs.Add(new(AssistantTurnRescueJob.Id, AssistantTurnRescueJob.Cron, typeof(AssistantTurnRescueJob)));

        messages.Add(ExpectedQueuedMessage.For<ExecuteAssistantTurn>(
            "assistant.execute-turn",
            [TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(1)],
            queue: "assistant"));
    }

    [Fact]
    public void Assistant_turn_message_carries_turn_id_and_platform_null_tenant_by_default()
    {
        var turnId = Guid.NewGuid();
        var message = new ExecuteAssistantTurn(turnId);

        Assert.Equal(turnId, message.TurnId);
        Assert.Null(message.TenantId);
    }
}
