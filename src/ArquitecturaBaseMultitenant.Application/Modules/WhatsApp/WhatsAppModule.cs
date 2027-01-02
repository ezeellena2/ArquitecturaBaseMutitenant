using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Actions;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Localization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
using ArquitecturaBaseMultitenant.Application.Services.ConversationTopics;
using ArquitecturaBaseMultitenant.Application.Services.Messaging;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp;

/// <summary>Registra casos de uso y adaptadores a los puertos neutrales del núcleo.</summary>
public static class WhatsAppModule
{
    /// <summary>Cola dedicada para los turnos del Asistente de WhatsApp: el bot primero (KAN-706).</summary>
    public const string AssistantQueueName = "whatsappassistant";

    /// <summary>
    /// Cola dedicada de las transcripciones de los audios del chat (KAN-706): una transcripción puede tardar minutos y una
    /// organización recibe audios en ráfaga, así que va aparte de <c>whatsappassistant</c> para que el bot no espere detrás.
    /// </summary>
    public const string TranscriptionQueueName = "whatsapptranscription";

    /// <summary>
    /// Los lugares por copia de <c>whatsappassistant</c>: el doble de los carriles del bot de una organización (4), así otra
    /// organización siempre encuentra lugar. Cada lugar usa una conexión de la app solo mientras dura cada sentencia; la IA se
    /// espera fuera de la transacción.
    /// </summary>
    public const int AssistantParallelMessages = 8;

    /// <summary>
    /// Cola dedicada del drenaje de la entrada, que puede bajar de Meta los archivos de una respuesta de Flow (KAN-695). Va
    /// aparte de <c>whatsapp</c> para que la entrada, de la que dependen las respuestas del bot, no espere detrás de las
    /// descargas de archivos.
    /// </summary>
    public const string InboundQueueName = "whatsappinbound";

    public static IServiceCollection AddWhatsAppModule(this IServiceCollection services)
    {
        services.AddScoped<IWhatsAppWebhookService, WhatsAppWebhookService>();
        services.AddScoped<IWhatsAppChatUploadService, WhatsAppChatUploadService>();
        services.AddScoped<ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency.IDurableIdempotencyContributor,
            WhatsAppChatFileDurableContributor>();
        services.AddWorkContributor<WhatsAppQueuedMessageContributor>();
        services.AddScoped<IWhatsAppInboundDrainService, WhatsAppInboundDrainService>();
        services.AddSingleton<ConversationActionCatalog>();
        services.AddSingleton<IConversationAction, OfferFormConversationAction>();
        services.AddSingleton<IConversationAction, ExactReplyConversationAction>();
        services.AddSingleton<IConversationAction, AnswerFromKnowledgeConversationAction>();
        services.AddSingleton<IConversationAction, AskButtonsConversationAction>();
        services.AddSingleton<IConversationAction, HandoffConversationAction>();
        services.AddSingleton<IConversationAction, IgnoreConversationAction>();
        services.AddSingleton<IConversationAction, ProposeAuthoringConversationAction>();
        services.AddTurnWork();
        AddAssistantTurn(services);
        services.AddScoped<IQueuedMessageConsumer<Models.DrainWhatsAppInbound>>(provider =>
            provider.GetRequiredService<IWhatsAppInboundDrainService>());
        services.AddScoped<IWhatsAppMessageRetentionService, WhatsAppMessageRetentionService>();
        services.AddScoped<IWhatsAppChatFileService, WhatsAppChatFileService>();
        services.AddScoped<WhatsAppFormDocumentSource>();
        services.AddScoped<WhatsAppDocumentChoiceWriter>();
        services.AddScoped<WhatsAppDocumentReplyTextBuilder>();
        services.AddScoped<IStructuredDocumentConversation, WhatsAppDocumentConversationWriter>();
        services.AddScoped<IWhatsAppDocumentCaseService, WhatsAppDocumentCaseService>();
        services.AddScoped<IStructuredDocumentOriginGuard>(provider => provider.GetRequiredService<WhatsAppFormDocumentSource>());
        services.AddScoped<IWhatsAppFormDocumentService, WhatsAppFormDocumentService>();
        services.AddScoped<IQueuedMessageConsumer<Models.PrepareWhatsAppFormDocument>>(provider => provider.GetRequiredService<IWhatsAppFormDocumentService>());
        services.AddScoped<WhatsAppChatAudioPolicy>();
        services.AddScoped<WhatsAppChatAudioWriter>();
        services.AddScoped<IWhatsAppChatAudioService, WhatsAppChatAudioService>();
        services.AddScoped<WhatsAppInboundMediaWriter>();
        services.AddScoped<WhatsAppFlowLocationWriter>();
        services.AddScoped<WhatsAppChatPrefillWriter>();
        services.AddScoped<WhatsAppOrganizationInboundContentWriter>();
        services.AddScoped<WhatsAppChatMediaWriter>();
        services.AddScoped<WhatsAppChatMediaResolver>();
        services.AddScoped<IFileUseContributor, WhatsAppChatFileUseContributor>();
        services.AddScoped<WhatsAppContactRemover>();
        AddServiceMessaging(services);
        services.AddScoped<Interfaces.Integrations.IWhatsAppInboundConsumer, WhatsAppBotWriter>();
        services.AddScoped<Interfaces.Integrations.IWhatsAppInboundConsumer, WhatsAppOrganizationInboundWriter>();
        services.AddScoped<Interfaces.Integrations.IWhatsAppInboundConsumer, PlatformWhatsAppInboundWriter>();
        services.AddScoped<WhatsAppSignInReplyIssuer>();
        services.AddScoped<WhatsAppAttentionBotWriter>();
        services.AddScoped<WhatsAppAttentionWriter>();
        services.AddScoped<IWhatsAppAttentionService, WhatsAppAttentionService>();
        services.AddScoped<IAssistantActionSource, WhatsAppAttentionActionSource>();
        services.AddScoped<IAssistantActionSource, WhatsAppAgentActionSource>();
        services.AddScoped<WhatsAppAgentDetailResolver>();
        services.AddScoped<WhatsAppDocumentActionPolicy>();
        services.AddScoped<WhatsAppAssistantLabelResolver>();
        services.AddScoped<WhatsAppConversationContentBuilder>();
        services.AddScoped<WhatsAppDocumentPrefillBuilder>();
        services.AddScoped<IWhatsAppAgentDirectoryService, WhatsAppAgentDirectoryService>();
        services.AddScoped<ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency.IDurableIdempotencyContributor,
            WhatsAppAgentCreationIdempotencyContributor>();
        services.AddScoped<IWhatsAppUnansweredTopicService, WhatsAppUnansweredTopicService>();
        services.AddScoped<IAssistantActionSource, WhatsAppUnansweredTopicActionSource>();
        services.AddScoped<ConversationTopicWriter<WhatsAppUnansweredTopic>>();
        services.AddScoped<INotificationSource, WhatsAppUnansweredNotificationSource>();
        services.AddScoped<PlatformWhatsAppBotWriter>();
        services.AddScoped<WhatsAppBotResolver>();
        services.AddScoped<WhatsAppModulePolicy>();
        // La cola de salida (Infrastructure) pregunta lo mismo, a la misma instancia del scope.
        services.AddScoped<Interfaces.Integrations.IWhatsAppModuleState>(provider => provider.GetRequiredService<WhatsAppModulePolicy>());
        services.AddScoped<WhatsAppBotReplyBuilder>();
        services.AddScoped<WhatsAppWebhookContactWriter>();
        services.AddScoped<WhatsAppWebhookWriter>();
        services.AddScoped<WhatsAppFlowReplyLossWriter>();
        services.AddScoped<WhatsAppFlowLossReceiptResolver>();
        services.AddScoped<IWhatsAppFlowReplyLossService, WhatsAppFlowReplyLossService>();
        services.AddScoped<IQueuedMessageConsumer<Models.ResendLostFlowReply>>(provider =>
            provider.GetRequiredService<IWhatsAppFlowReplyLossService>());
        AddInboundProcessing(services);
        services.AddScoped<ILoginCodeAdmission, WhatsAppCodeQuotaIssuer>();
        services.AddScoped<ILoginCodeChannel, WhatsAppLoginCodeChannel>();
        // Reemplaza la versión apagada del núcleo, que se registra antes con TryAdd (C12 de la E12 y B6 de la E14).
        services.AddScoped<ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData.IStructuredInboxAccess,
            WhatsAppStructuredInboxAccess>();
        services.AddScoped<ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData.IStructuredContactSource,
            WhatsAppStructuredContactSource>();
        services.AddScoped<ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData.IStructuredFormChannel,
            WhatsAppStructuredFormChannel>();
        services.AddScoped<ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData.IStructuredRecordActionChannel,
            WhatsAppStructuredRecordActionChannel>();
        services.AddScoped<WhatsAppFormActionTargetResolver>();
        services.AddScoped<WhatsAppFormActionPayloadBuilder>();
        services.AddScoped<WhatsAppFormActionNoticeIssuer>();
        services.AddScoped<WhatsAppFormActionSettlementWriter>();
        services.AddScoped<IWhatsAppFormActionMirrorService, WhatsAppFormActionMirrorService>();
        services.AddScoped<ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData.IStructuredRecordOriginSource,
            WhatsAppStructuredRecordOriginSource>();
        AddFlowPublication(services);
        AddFlowRetirement(services);
        services.AddScoped<IInvitationChannel, WhatsAppInvitationChannel>();
        services.AddScoped<IAccountNoticeChannel, WhatsAppAccountNoticeChannel>();
        services.AddScoped<IOutboxAcceptanceContinuation, WhatsAppAudioCaptionIssuer>();
        services.AddScoped<IOutboxRetentionParticipant, WhatsAppOutboxRetentionParticipant>();
        services.AddScoped<ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity.IPhoneLinkObserver, WhatsAppPhoneLinkObserver>();
        services.AddScoped<ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Organization.IMemberAccessObserver, WhatsAppMemberAccessObserver>();
        services.AddScoped<ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform.IPlatformOperatorAccessObserver, PlatformWhatsAppOperatorAccessObserver>();
        services.AddScoped<IWhatsAppAccountSuspensionService, WhatsAppAccountSuspensionService>();
        services.AddScoped<ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal.IAccountDeletionParticipant, WhatsAppAccountDeletionParticipant>();
        services.AddSingleton<IErrorTextSource, WhatsAppErrorTextSource>();
        services.AddSingleton<IAuditTextSource, WhatsAppAuditTextSource>();
        services.AddSingleton<ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features.IFeatureDefinitionContributor, WhatsAppFeatureDefinitionContributor>();
        services.AddScoped<ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features.IModuleActivationObserver, WhatsAppModuleActivationObserver>();
        services.AddScoped<ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features.IFeatureAvailabilityPolicy, WhatsAppAvailabilityPolicy>();
        services.AddScoped<IWhatsAppChannelBootstrapService, WhatsAppChannelBootstrapService>();
        services.AddScoped<WhatsAppChannelAuditWriter>();
        services.AddScoped<WhatsAppChannelCreator>();
        services.AddScoped<WhatsAppChannelUsageWriter>();
        services.AddScoped<WhatsAppDeliveryStatusWriter>();
        services.AddScoped<WhatsAppOutboxRetentionWriter>();
        AddBroadcasts(services);
        services.AddScoped<ArquitecturaBaseMultitenant.Application.Interfaces.Services.IPendingItemSource, WhatsAppNumberPendingItems>();
        services.AddScoped<ArquitecturaBaseMultitenant.Application.Interfaces.Services.IPendingItemSource, WhatsAppBroadcastPendingItems>();
        services.AddScoped<ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features.IModuleHomeCardSource, WhatsAppModuleHomeCardSource>();
        services.AddScoped<IWhatsAppNumberService, WhatsAppNumberService>();
        services.AddScoped<IPlatformWhatsAppNumberService, PlatformWhatsAppNumberService>();
        services.AddScoped<IWhatsAppBotService, WhatsAppBotService>();
        services.AddScoped<IPlatformWhatsAppBotService, PlatformWhatsAppBotService>();
        services.AddScoped<IOrganizationWhatsAppTeamService, WhatsAppTeamService>();
        services.AddScoped<IWhatsAppTeamService>(provider => provider.GetRequiredService<IOrganizationWhatsAppTeamService>());
        services.AddScoped<IPlatformWhatsAppTeamService, PlatformWhatsAppTeamService>();
        services.AddScoped<WhatsAppTeamWriter>();
        services.AddScoped<WhatsAppTeamGuard>();
        services.AddScoped<WhatsAppConversationMessageWriter>();
        services.AddScoped<WhatsAppLiveNoticeIssuer>();
        services.AddScoped<ILiveNoticeTopicGuard, WhatsAppLiveNoticeGuard>();
        services.AddScoped<WhatsAppConversationEditor>();
        services.AddScoped<WhatsAppTransferOptionsBuilder>();
        services.AddScoped<WhatsAppAttendancePolicy>();
        // Las bandejas y el contador de sin tomar comparten la instancia del scope.
        services.AddScoped<WhatsAppConversationService>();
        services.AddScoped<IWhatsAppConversationService>(provider => provider.GetRequiredService<WhatsAppConversationService>());
        services.AddScoped<IWhatsAppUntakenService>(provider => provider.GetRequiredService<WhatsAppConversationService>());
        services.AddScoped<IPlatformWhatsAppConversationService, PlatformWhatsAppConversationService>();
        services.AddScoped<IPlatformWhatsAppUntakenService, PlatformWhatsAppUntakenService>();
        AddSettings(services);
        services.AddScoped<WhatsAppTeamResponseBuilder>();
        services.AddScoped<WhatsAppFormCardBuilder>();
        services.AddScoped<IWhatsAppChatFileReadService, WhatsAppChatFileReadService>();
        services.AddScoped<WhatsAppConversationResponseBuilder>();
        services.AddScoped<WhatsAppReplyIssuer>();
        services.AddScoped<WhatsAppRecipientCultureResolver>();
        services.AddScoped<WhatsAppFormSendPolicy>();
        services.AddScoped<WhatsAppFlowSessionBuilder>();
        services.AddScoped<WhatsAppFormIssuer>();
        services.AddScoped<WhatsAppDocumentOfferIssuer>();
        services.AddScoped<WhatsAppAssistantFormOfferIssuer>();
        services.AddScoped<IWhatsAppAssistantFormOfferIssuer>(provider => provider.GetRequiredService<WhatsAppAssistantFormOfferIssuer>());
        services.AddScoped<WhatsAppSuggestionWriter>();
        services.AddScoped<IWhatsAppSuggestionService, WhatsAppSuggestionService>();
        AddFormSending(services);
        AddFlowReplies(services);
        services.AddScoped<PlatformWhatsAppOperatorResolver>();
        services.AddScoped<PlatformWhatsAppAuditWriter>();
        services.AddScoped<WhatsAppContactImportResolver>();
        services.AddScoped<WhatsAppConversationLinkWriter>();
        services.AddScoped<WhatsAppAuthoringInputResolver>();
        services.AddScoped<ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData.IStructuredChannelAuthoringImportLookup,
            WhatsAppAuthoringImportLookup>();
        services.AddScoped<WhatsAppAuthoringContextResolver>();
        services.AddScoped<WhatsAppAuthoringTurnWriter>();
        services.AddScoped<WhatsAppAuthoringNoticeWriter>();
        services.AddScoped<IWhatsAppConversationAuthoringService, WhatsAppConversationAuthoringService>();
        services.AddScoped<ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Engagement.IConsumerInteractionSource, WhatsAppConsumerInteractionSource>();
        AddWaitingNotices(services);
        services.AddScoped<IWhatsAppContactService, WhatsAppContactService>();
        services.AddScoped<IWhatsAppTemplateService, WhatsAppTemplateService>();
        services.AddScoped<IPlatformWhatsAppTemplateService, PlatformWhatsAppTemplateService>();
        AddTemplateSync(services);
        services.AddScoped<WhatsAppTemplateIssuer>();
        services.AddScoped<WhatsAppTemplateStateWriter>();
        services.AddScoped<WhatsAppTemplateResponseBuilder>();
        services.AddScoped<WhatsAppCostResolver>();
        services.AddScoped<WhatsAppAccountDataRemover>();
        services.AddScoped<IWhatsAppPhoneImportService, WhatsAppPhoneImportService>();
        services.AddScoped<WhatsAppPhoneImportResolver>();
        services.AddOptions<WhatsAppQuotaOptions>()
            .BindConfiguration(WhatsAppQuotaOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddScoped<WhatsAppPhoneImportQuotaGuard>();
        // Los mismos topes para cada invitación por WhatsApp que emite el núcleo, como un reenvío desde Usuarios (B9).
        services.AddScoped<IInvitationAdmission>(provider => provider.GetRequiredService<WhatsAppPhoneImportQuotaGuard>());
        services.AddScoped<IPersonalWhatsAppService, PersonalWhatsAppService>();
        services.AddScoped<IPersonalWhatsAppAccountService, PersonalWhatsAppAccountService>();
        services.AddScoped<IPersonalWhatsAppChatLinkService, PersonalWhatsAppChatLinkService>();
        services.AddScoped<PersonalWhatsAppMembershipResolver>();
        services.AddScoped<PersonalWhatsAppChatLinkGuard>();
        services.AddScoped<PersonalWhatsAppLinkCodeIssuer>();
        return services;
    }

    /// <summary>El turno del asistente en un chat: qué puede hacer, qué contesta y cómo queda registrado.</summary>
    private static void AddAssistantTurn(IServiceCollection services)
    {
        services.AddScoped<WhatsAppAssistantCounterGuard>();
        services.AddScoped<WhatsAppDocumentMenuGuard>();
        services.AddScoped<WhatsAppResponseMenuBuilder>();
        services.AddScoped<WhatsAppResponseMenuGuard>();
        services.AddScoped<WhatsAppResponseMenuWriter>();
        services.AddScoped<WhatsAppResponseMenuIssuer>();
        services.AddScoped<WhatsAppGuidanceWriter>();
        // ADR 0060. Solo se enciende el inicio de nuevas botoneras cuando las versiones de reversión ya las leen.
        services.AddSingleton<Predicate<WhatsAppChat>>(static _ => false);
        // ADR 0060. Solo el inicio de ofertas espera a que todas las copias sepan leerlas.
        services.AddSingleton<Predicate<Models.PrepareWhatsAppFormDocument>>(static _ => false);
        services.AddScoped<WhatsAppDocumentMenuWriter>();
        services.AddScoped<WhatsAppDocumentMenuIssuer>();
        services.AddScoped<WhatsAppAssistantTurnIssuer>();
        services.AddScoped<WhatsAppAssistantTurnPolicy>();
        services.AddScoped<WhatsAppAgentResolver>();
        services.AddScoped<WhatsAppAssistantMenuGuard>();
        services.AddScoped<WhatsAppAssistantButtonWriter>();
        services.AddScoped<WhatsAppAuthoringButtonWriter>();
        services.AddScoped<WhatsAppAssistantTurnWriter>();
        services.AddScoped<WhatsAppAppOnlyFormReplyBuilder>();
        services.AddScoped<WhatsAppAppOnlyFormGuard>();
        services.AddScoped<WhatsAppConversationTurnBuilder>();
        services.AddScoped<WhatsAppAssistantActionWriter>();
        services.AddScoped<WhatsAppAuthoringProposalWriter>();
        services.AddScoped<IWhatsAppAssistantActionReadService, WhatsAppAssistantActionReadService>();
        services.AddScoped<WhatsAppHandoffWriter>();
        services.AddScoped<IWhatsAppAssistantDeliveryService, WhatsAppAssistantDeliveryService>();
        services.AddScoped<WhatsAppAssistantSettlementWriter>();
        AddPersonQuestions(services);
        services.TryAddScoped<IWhatsAppAssistantFormOfferIssuer, DisabledWhatsAppAssistantFormOfferIssuer>();
    }

    /// <summary>La pregunta de un empleado a su Asistente (E2). Sin el módulo Asistente ninguna de sus piezas encuentra a quién preguntarle.</summary>
    private static void AddPersonQuestions(IServiceCollection services)
    {
        services.AddScoped<WhatsAppLinkedQuestionRequester>();
        services.AddScoped<WhatsAppPersonAccessResolver>();
        services.AddScoped<WhatsAppPersonContextResolver>();
        services.AddScoped<WhatsAppPersonQuestionResolver>();
        services.AddScoped<WhatsAppPersonTextBuilder>();
        services.AddScoped<WhatsAppPersonHandoffWriter>();
        services.AddScoped<WhatsAppPersonReplyWriter>();
        services.AddScoped<WhatsAppPersonQuestionWriter>();
        services.AddScoped<WhatsAppLinkedActionRequester>();
        services.AddScoped<WhatsAppPersonActionWriter>();
        services.AddScoped<WhatsAppLinkedDeliveryGuard>();
        services.AddScoped<WhatsAppEmployeeRequestRequester>();
        services.AddScoped<ILinkedPersonChannel, WhatsAppPersonChannelIssuer>();
        services.AddScoped<IWhatsAppPersonQuestionService, WhatsAppPersonQuestionService>();
        services.AddScoped<IWhatsAppPersonActionService, WhatsAppPersonActionService>();
        services.AddScoped<IQueuedMessageConsumer<Models.SaveWhatsAppAssistantAction>>(provider =>
            provider.GetRequiredService<IWhatsAppPersonActionService>());
        services.AddScoped<IQueuedMessageConsumer<Models.AskWhatsAppPersonQuestion>>(provider =>
            provider.GetRequiredService<IWhatsAppPersonQuestionService>());
        services.AddScoped<IQueuedMessageConsumer<Models.DeliverWhatsAppPersonAnswer>>(provider =>
            provider.GetRequiredService<IWhatsAppPersonQuestionService>());
        services.AddScoped<IQueuedMessageConsumer<Models.ResumeWhatsAppPersonQuestion>>(provider =>
            provider.GetRequiredService<IWhatsAppPersonQuestionService>());
    }

    private static void AddSettings(IServiceCollection services)
    {
        services.AddScoped<WhatsAppSettingsResolver>();
        services.AddScoped<ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features.IModuleLimitContributor, WhatsAppModuleLimitContributor>();
        services.AddScoped<IWhatsAppSettingsService, WhatsAppSettingsService>();
        services.AddScoped<IPlatformWhatsAppSettingsService, PlatformWhatsAppSettingsService>();
        services.AddScoped<Interfaces.Integrations.IWhatsAppChatRetentionPolicy>(provider => provider.GetRequiredService<WhatsAppSettingsResolver>());
        services.AddScoped<IReadCapabilitySource, WhatsAppReadSource>();
        services.AddScoped<IReadCapabilitySource, WhatsAppUnansweredTopicReadSource>();
        services.AddScoped<IAssistantScreenSource, WhatsAppScreenSource>();
    }

    private static void AddFlowPublication(IServiceCollection services)
    {
        services.AddScoped<WhatsAppFlowResolutionWriter>();
        services.AddScoped<IWhatsAppFlowPublicationService, WhatsAppFlowPublicationService>();
    }

    /// <summary>El retiro en Meta de los Flows que ya no se usan: sus señales, sus fases y el pedido a Meta (E17 y trabajo 13).</summary>
    private static void AddFlowRetirement(IServiceCollection services)
    {
        services.AddScoped<WhatsAppFlowDeprecationTriggerIssuer>();
        services.AddScoped<WhatsAppFlowDeprecationRequester>();
        services.AddScoped<IWhatsAppFlowDeprecationService, WhatsAppFlowDeprecationService>();
        services.AddScoped<IWhatsAppFlowDeprecationTriggerService, WhatsAppFlowDeprecationTriggerService>();
        services.AddScoped<IQueuedMessageConsumer<Models.CheckWhatsAppFlowDeprecation>>(provider =>
            provider.GetRequiredService<IWhatsAppFlowDeprecationTriggerService>());
    }

    private static void AddFormSending(IServiceCollection services)
    {
        services.AddScoped<IWhatsAppFormSendService, WhatsAppFormSendService>();
        services.AddScoped<IWhatsAppFlowDeliveryService, WhatsAppFlowDeliveryService>();
    }

    private static void AddFlowReplies(IServiceCollection services)
    {
        services.AddScoped<WhatsAppFlowReplyCompletionWriter>();
        services.AddScoped<WhatsAppFlowReplyChatWriter>();
        services.AddScoped<WhatsAppFlowReplyClaimWriter>();
        services.AddScoped<WhatsAppFlowReplyRetryWriter>();
        services.AddScoped<IWhatsAppFlowReplyService, WhatsAppFlowReplyService>();
    }

    /// <summary>El correo «Chats esperando»: quién cuenta, la señal de cada espera, su consumidor y la marca que evita repetirlo.</summary>
    private static void AddWaitingNotices(IServiceCollection services)
    {
        services.AddScoped<WhatsAppPausedReplyWriter>();
        services.AddScoped<INoticeRecipientObserver, WhatsAppWaitingRecipientObserver>();
        services.AddScoped<IQueuedMessageConsumer<Models.RecheckWhatsAppWaitingNotices>>(provider =>
            provider.GetRequiredService<IWhatsAppWaitingNoticeTriggerService>());
        services.AddScoped<WhatsAppWaitingNoticePolicy>();
        services.AddScoped<WhatsAppWaitingNoticeWriter>();
        services.AddScoped<WhatsAppWaitingNoticeTriggerIssuer>();
        services.AddScoped<WhatsAppWaitingNotifier>();
        foreach (var inbox in new WhatsAppInbox?[] { WhatsAppInbox.Customers, WhatsAppInbox.Internal, null })
            services.AddScoped<IEmailDispatchPolicy>(provider => new WhatsAppWaitingDeliveryPolicy(inbox,
                provider.GetRequiredService<WhatsAppWaitingNoticePolicy>(), provider.GetRequiredService<WhatsAppAttendancePolicy>(),
                provider.GetRequiredService<IUserLookup>(), provider.GetRequiredService<IUserRepository>(),
                provider.GetRequiredService<ITenantScope>()));
        services.AddScoped<IWhatsAppWaitingNoticeService, WhatsAppWaitingNoticeService>();
        services.AddScoped<IWhatsAppWaitingNoticeTriggerService, WhatsAppWaitingNoticeTriggerService>();
        services.AddScoped<IQueuedMessageConsumer<Models.CheckWhatsAppWaitingNotices>>(provider =>
            provider.GetRequiredService<IWhatsAppWaitingNoticeTriggerService>());
    }

    private static void AddBroadcasts(IServiceCollection services)
    {
        services.AddScoped<WhatsAppBroadcastSettlementWriter>();
        services.AddScoped<WhatsAppBroadcastQueueWriter>();
        services.AddScoped<IWhatsAppBroadcastDeliveryService, WhatsAppBroadcastDeliveryService>();
        services.AddScoped<WhatsAppBroadcastChannelResolver>();
        services.AddScoped<WhatsAppBroadcastBudgetResolver>();
        services.AddScoped<WhatsAppBroadcastPolicy>();
        services.AddScoped<WhatsAppBroadcastRecipientWriter>();
        services.AddScoped<WhatsAppBroadcastTriggerIssuer>();
        services.AddScoped<WhatsAppBroadcastPlatformObserver>();
        services.AddScoped<INoticeRecipientObserver>(provider => provider.GetRequiredService<WhatsAppBroadcastPlatformObserver>());
        services.AddScoped<IOutboxValidityObserver>(provider => provider.GetRequiredService<WhatsAppBroadcastPlatformObserver>());
        services.AddScoped<IQueuedMessageConsumer<Models.TriggerWhatsAppBroadcast>>(provider =>
            provider.GetRequiredService<IWhatsAppBroadcastTriggerService>());
        services.AddScoped<IQueuedMessageConsumer<Models.CheckWhatsAppBroadcasts>>(provider =>
            provider.GetRequiredService<IWhatsAppBroadcastTriggerService>());
        services.AddScoped<IQueuedMessageConsumer<Models.RecheckWhatsAppBroadcasts>>(provider =>
            provider.GetRequiredService<IWhatsAppBroadcastTriggerService>());
        services.AddScoped<IWhatsAppBroadcastDispatchService, WhatsAppBroadcastDispatchService>();
        services.AddScoped<IWhatsAppBroadcastTriggerService, WhatsAppBroadcastTriggerService>();
        services.AddScoped<IWhatsAppBroadcastService, WhatsAppBroadcastService>();
    }

    private static void AddInboundProcessing(IServiceCollection services)
    {
        services.AddScoped<ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal.IMembershipEndParticipant, WhatsAppMembershipEndParticipant>();
        services.AddScoped<IWhatsAppInboundService, WhatsAppInboundService>();
        services.AddScoped<WhatsAppInboundGuard>();
        services.AddScoped<WhatsAppAssistantAccessGuard>();
        services.AddScoped<WhatsAppAssistantConsentGuard>();
        services.AddScoped<WhatsAppAssistantConsentWriter>();
        services.AddScoped<IWhatsAppAssistantConsentService, WhatsAppAssistantConsentService>();
        services.AddScoped<IWhatsAppAssistantConsentReadService, WhatsAppAssistantConsentReadService>();
        services.AddScoped<WhatsAppInboundRetryWriter>();
    }

    private static void AddServiceMessaging(IServiceCollection services)
    {
        services.AddScoped<PlatformWhatsAppServiceRequestWriter>();
        services.AddScoped<IServiceRequestPhotoSource, WhatsAppServiceRequestPhotoSource>();
        services.AddScoped<IChannelSender, WhatsAppServiceRequestSender>();
        services.Replace(ServiceDescriptor.Scoped<IServiceNoticeAvailability, WhatsAppServiceNoticeAvailability>());
        services.Replace(ServiceDescriptor.Scoped<IServiceNoticeSender, WhatsAppServiceNoticeSender>());
        services.AddScoped<WhatsAppDeliveryObserver>();
        services.AddScoped<IOutboxDeliveryObserver>(provider => provider.GetRequiredService<WhatsAppDeliveryObserver>());
        services.AddScoped<IOutboxDeliveryObserver, WhatsAppServiceNoticeObserver>();
        services.AddScoped<Interfaces.Integrations.IWhatsAppInboundConsumer, WhatsAppServiceNoticeReplyIssuer>();
        services.AddScoped<Interfaces.Integrations.IWhatsAppServiceNoticeReplyBuilder, WhatsAppServiceNoticeReplyBuilder>();
    }

    private static void AddTemplateSync(IServiceCollection services)
    {
        services.AddScoped<WhatsAppTemplateOperationWriter>();
        services.AddScoped<IWhatsAppTemplateOperationService, WhatsAppTemplateOperationService>();
        services.AddScoped<IWhatsAppTemplateSyncService, WhatsAppTemplateSyncService>();
        services.AddScoped<IWhatsAppTemplateSyncTriggerService, WhatsAppTemplateSyncTriggerService>();
        services.AddScoped<IQueuedMessageConsumer<Models.SyncWhatsAppTemplates>>(provider =>
            provider.GetRequiredService<IWhatsAppTemplateSyncTriggerService>());
        services.AddScoped<WhatsAppTemplateRefreshRequester>();
    }

    /// <summary>
    /// Los trabajos del turno de la organización (ADR 0080) y los consumidores del sobre de la versión anterior (0060): el bot,
    /// las descargas, las transcripciones y los avisos copiados de Formularios (KAN-706).
    /// </summary>
    private static void AddTurnWork(this IServiceCollection services)
    {
        services.AddScoped<IWhatsAppAssistantTurnService, WhatsAppAssistantTurnService>();
        services.AddScoped<WhatsAppAuthoringDeliveryGuard>();
        // El sobre por ráfaga de la versión anterior (0060) y el turno de la organización (ADR 0080), del mismo servicio.
        services.AddScoped<IQueuedMessageConsumer<Models.RunWhatsAppAssistantTurn>>(provider =>
            provider.GetRequiredService<IWhatsAppAssistantTurnService>());
        services.AddScoped<IOrganizationTurnWork<Models.RunWhatsAppAssistantTurns>>(provider =>
            provider.GetRequiredService<IWhatsAppAssistantTurnService>());
        // El consumidor del turno es el común de Infrastructure (AddOrganizationTurn); el módulo aporta su trabajo (ADR 0080).
        services.AddScoped<IOrganizationTurnWork<Models.DownloadChatMedia>>(provider => provider.GetRequiredService<IWhatsAppChatFileService>());
        services.AddScoped<IQueuedMessageConsumer<Models.TranscribeWhatsAppChatAudio>>(provider =>
            provider.GetRequiredService<IWhatsAppChatAudioService>());
        services.AddScoped<IOrganizationTurnWork<Models.TranscribeWhatsAppChatAudios>>(provider =>
            provider.GetRequiredService<IWhatsAppChatAudioService>());
        services.AddScoped<WhatsAppTranscriptionIssuer>();
        services.AddScoped<IQueuedMessageConsumer<Models.CopyWhatsAppFormActionNotice>>(provider =>
            provider.GetRequiredService<IWhatsAppFormActionMirrorService>());
        services.AddScoped<IOrganizationTurnWork<Models.CopyWhatsAppFormActionNotices>>(provider =>
            provider.GetRequiredService<IWhatsAppFormActionMirrorService>());
    }
}
