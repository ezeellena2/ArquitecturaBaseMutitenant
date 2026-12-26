using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Retention;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Hosting;

/// <summary>Trabajos recurrentes y mensajes durables aportados por el módulo Asistente (KAN-398).</summary>
public sealed partial class BackgroundCatalogTests
{
    static partial void ContributeAssistantCatalog(
        List<ExpectedScheduledJob> jobs,
        List<ExpectedQueuedMessage> messages,
        IServiceProvider services)
    {
        var options = services.GetRequiredService<IOptions<AssistantOptions>>().Value;
        jobs.Add(new(AssistantRetentionJob.Id, AssistantRetentionJob.Cron, typeof(AssistantRetentionJob)));
        jobs.Add(new(AssistantSnapshotRetentionJob.Id, AssistantSnapshotRetentionJob.Cron, typeof(AssistantSnapshotRetentionJob)));

        messages.Add(ExpectedQueuedMessage.For<TranscribeAssistantAudio>(
            "assistant.transcribe-audio",
            [TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(1)],
            runsAsPlatform: false,
            queue: "assistant",
            executionTimeout: TimeSpan.FromSeconds(AssistantOperationPolicy.MaxTurnTimeoutSeconds) + options.FinalizationTimeout + options.FinalizationTimeout,
            resolvesTenantKind: true));
        messages.Add(ExpectedQueuedMessage.For<ExecuteAssistantTurn>(
            "assistant.execute-turn",
            [TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(1)],
            queue: "assistant",
            executionTimeout: TimeSpan.FromSeconds(AssistantOperationPolicy.MaxTurnTimeoutSeconds) + options.FinalizationTimeout + options.FinalizationTimeout));
        messages.Add(ExpectedQueuedMessage.For<RecheckAssistantBudgetAlerts>(
            "assistant.recheck-budget-alerts",
            QueuedMessageDefinition.DoublingDelays(TimeSpan.FromSeconds(30), TimeSpan.FromHours(1), TimeSpan.FromDays(1))));
        messages.Add(ExpectedQueuedMessage.For<DeleteReleasedAssistantFiles>(
            "assistant.delete-released-files",
            QueuedMessageDefinition.DoublingDelays(TimeSpan.FromSeconds(30), TimeSpan.FromHours(1), TimeSpan.FromDays(1)),
            queue: "files", requiresKeyRing: false, runsAsPlatform: false, executionTimeout: TimeSpan.FromMinutes(2)));
    }

    /// <summary>
    /// Un turno corre hasta su plazo (3 min) y se cierra con el suyo: la cola no le cancela el token a los 60 s, que lo cortaría a
    /// mitad de la respuesta y lo cerraría como incierto y cobrado.
    /// </summary>
    [Fact]
    public void Assistant_turn_runs_until_its_own_deadline_before_the_queue_cancels_it()
    {
        var options = factory.Services.GetRequiredService<IOptions<AssistantOptions>>().Value;
        var timeout = DeadlineFor(typeof(ExecuteAssistantTurn));

        Assert.True(timeout > options.TurnTimeout + options.FinalizationTimeout);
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
