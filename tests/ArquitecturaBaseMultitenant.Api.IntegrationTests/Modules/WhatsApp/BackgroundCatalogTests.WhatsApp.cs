using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Retention;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Hosting;

/// <summary>Trabajos recurrentes y mensajes durables aportados por el módulo WhatsApp (KAN-398).</summary>
public sealed partial class BackgroundCatalogTests
{
    static partial void ContributeWhatsAppCatalog(
        List<ExpectedScheduledJob> jobs,
        List<ExpectedQueuedMessage> messages)
    {
        jobs.Add(new(WhatsAppMessageRetentionJob.Id, WhatsAppMessageRetentionJob.Cron, typeof(WhatsAppMessageRetentionJob)));
        jobs.Add(new(WhatsAppFlowSessionCleanupJob.Id, WhatsAppFlowSessionCleanupJob.Cron, typeof(WhatsAppFlowSessionCleanupJob)));
        jobs.Add(new(WhatsAppTemplateSyncJob.Id, WhatsAppTemplateSyncJob.Cron, typeof(WhatsAppTemplateSyncJob)));

        messages.Add(ExpectedQueuedMessage.For<DownloadChatMedia>(
            "whatsapp.download-chat-media",
            [TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(2)],
            queue: "whatsapp", runsAsPlatform: false, executionTimeout: TimeSpan.FromMinutes(2), resolvesTenantKind: true));
        messages.Add(ExpectedQueuedMessage.For<PrepareWhatsAppFormDocument>(
            "whatsapp.prepare-form-document",
            QueuedMessageDefinition.DoublingDelays(TimeSpan.FromSeconds(30), TimeSpan.FromHours(1), TimeSpan.FromDays(1)),
            queue: "whatsappassistant", runsAsPlatform: false, executionTimeout: TimeSpan.FromMinutes(5), resolvesTenantKind: true));
        messages.Add(ExpectedQueuedMessage.For<DrainWhatsAppInbound>(
            "whatsapp.drain-inbound",
            [TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(2)],
            queue: "whatsappinbound", executionTimeout: TimeSpan.FromMinutes(3)));
        // KAN-705 y KAN-706: el turno de cada organización; el sobre por ítem de la versión anterior se sigue atendiendo (0060).
        messages.Add(ExpectedQueuedMessage.For<RunWhatsAppAssistantTurns>(
            "whatsapp.run-assistant-turns",
            [TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(2)],
            queue: "whatsappassistant", runsAsPlatform: false, executionTimeout: TimeSpan.FromMinutes(5), resolvesTenantKind: true));
        messages.Add(ExpectedQueuedMessage.For<TranscribeWhatsAppChatAudios>(
            "whatsapp.transcribe-chat-audios",
            [TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(2)],
            queue: "whatsapptranscription", runsAsPlatform: false, executionTimeout: TimeSpan.FromMinutes(5), resolvesTenantKind: true));
        messages.Add(ExpectedQueuedMessage.For<CopyWhatsAppFormActionNotices>(
            "whatsapp.copy-form-action-notices",
            [TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(2)],
            queue: "whatsapp", runsAsPlatform: false, resolvesTenantKind: true));
        messages.Add(ExpectedQueuedMessage.For<RunWhatsAppAssistantTurn>(
            "whatsapp.run-assistant-turn",
            [TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(2)],
            queue: "whatsappassistant", runsAsPlatform: false, executionTimeout: TimeSpan.FromMinutes(2)));
        messages.Add(ExpectedQueuedMessage.For<SyncWhatsAppTemplates>(
            "whatsapp.sync-templates",
            QueuedMessageDefinition.DoublingDelays(TimeSpan.FromSeconds(30), TimeSpan.FromHours(1), TimeSpan.FromDays(1)),
            queue: "whatsapp", runsAsPlatform: false, executionTimeout: TimeSpan.FromMinutes(3)));
        messages.Add(ExpectedQueuedMessage.For<TranscribeWhatsAppChatAudio>(
            "whatsapp.transcribe-chat-audio",
            [TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(2)],
            queue: "whatsappassistant", runsAsPlatform: false, executionTimeout: TimeSpan.FromMinutes(2)));
        messages.Add(ExpectedQueuedMessage.For<TriggerWhatsAppBroadcast>(
            "whatsapp.trigger-broadcast",
            QueuedMessageDefinition.DoublingDelays(TimeSpan.FromSeconds(30), TimeSpan.FromHours(1), TimeSpan.FromDays(1)),
            queue: "whatsapp", runsAsPlatform: false, executionTimeout: TimeSpan.FromMinutes(2)));
        messages.Add(ExpectedQueuedMessage.For<CheckWhatsAppBroadcasts>(
            "whatsapp.check-broadcasts",
            QueuedMessageDefinition.DoublingDelays(TimeSpan.FromSeconds(30), TimeSpan.FromHours(1), TimeSpan.FromDays(1)),
            queue: "whatsapp", runsAsPlatform: false, executionTimeout: TimeSpan.FromMinutes(2)));
        messages.Add(ExpectedQueuedMessage.For<RecheckWhatsAppBroadcasts>(
            "whatsapp.recheck-broadcasts",
            QueuedMessageDefinition.DoublingDelays(TimeSpan.FromSeconds(30), TimeSpan.FromHours(1), TimeSpan.FromDays(1)),
            queue: "whatsapp"));
        messages.Add(ExpectedQueuedMessage.For<AskWhatsAppPersonQuestion>(
            "whatsapp.ask-person-question",
            [TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(2)],
            queue: "whatsappassistant", runsAsPlatform: false, resolvesTenantKind: true));
        messages.Add(ExpectedQueuedMessage.For<DeliverWhatsAppPersonAnswer>(
            "whatsapp.deliver-person-answer",
            [TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(2)],
            queue: "whatsappassistant", runsAsPlatform: false, resolvesTenantKind: true));
        messages.Add(ExpectedQueuedMessage.For<ResumeWhatsAppPersonQuestion>(
            "whatsapp.resume-person-question",
            [TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(2)],
            queue: "whatsappassistant"));
        messages.Add(ExpectedQueuedMessage.For<SaveWhatsAppAssistantAction>(
            "whatsapp.save-assistant-action",
            QueuedMessageDefinition.DoublingDelays(TimeSpan.FromSeconds(5), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(20)),
            queue: "whatsappassistant", runsAsPlatform: false, resolvesTenantKind: true));
        messages.Add(ExpectedQueuedMessage.For<CheckWhatsAppFlowDeprecation>(
            "whatsapp.check-flow-deprecation",
            QueuedMessageDefinition.DoublingDelays(TimeSpan.FromSeconds(30), TimeSpan.FromHours(1), TimeSpan.FromDays(1)),
            queue: "whatsapp", runsAsPlatform: false,
            executionTimeout: TimeSpan.FromMinutes(4)));
        messages.Add(ExpectedQueuedMessage.For<ResendLostFlowReply>(
            "whatsapp.resend-lost-flow-reply",
            [TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(2)],
            runsAsPlatform: false, allowsSystemRouting: true));
        messages.Add(ExpectedQueuedMessage.For<CheckWhatsAppWaitingNotices>(
            "whatsapp.check-waiting-notices",
            QueuedMessageDefinition.DoublingDelays(TimeSpan.FromSeconds(30), TimeSpan.FromHours(1), TimeSpan.FromDays(1)),
            runsAsPlatform: false));
        messages.Add(ExpectedQueuedMessage.For<RecheckWhatsAppWaitingNotices>(
            "whatsapp.recheck-waiting-notices",
            QueuedMessageDefinition.DoublingDelays(TimeSpan.FromSeconds(30), TimeSpan.FromHours(1), TimeSpan.FromDays(1))));
        messages.Add(ExpectedQueuedMessage.For<CopyWhatsAppFormActionNotice>(
            "whatsapp.copy-form-action-notice",
            [TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(2)],
            queue: "whatsapp", runsAsPlatform: false));
    }

    [Fact]
    public void The_flow_retirement_is_repeated_after_a_failure_or_an_interruption_and_a_turn_fits_in_its_lease()
    {
        var definition = factory.Services.GetRequiredService<QueuedMessageCatalog>().GetRequired(typeof(CheckWhatsAppFlowDeprecation));

        Assert.True(definition.RetriesFailures);
        Assert.Equal(QueuedMessageInterruption.Retry, definition.OnInterruption);
        Assert.InRange(definition.RetryDelays.Sum(delay => delay.TotalHours), 24, 25);
        // Lo que espera a Meta entra en la reserva del vínculo, y el turno que empezó a tiempo, en el plazo del mensaje.
        Assert.True(WhatsAppFlowDeprecationRequester.MetaBudget < WhatsAppFlowDeprecationService.LeaseDuration);
        Assert.True(TimeSpan.FromMinutes(1) + WhatsAppFlowDeprecationRequester.MetaBudget < definition.EffectiveExecutionTimeout);
    }

    [Fact]
    public void WhatsApp_inbound_drain_signal_defaults_to_platform_null_tenant()
    {
        var message = new DrainWhatsAppInbound();

        Assert.Null(message.TenantId);
        // KAN-706: el bot de una organización corre en varios carriles, pero nunca ocupa todos los lugares de la copia.
        Assert.True(WhatsAppQueuedMessageContributor.AssistantLanesPerOrganization > 1);
        Assert.True(WhatsAppQueuedMessageContributor.AssistantLanesPerOrganization * 2 <= WhatsAppModule.AssistantParallelMessages);
    }
}
