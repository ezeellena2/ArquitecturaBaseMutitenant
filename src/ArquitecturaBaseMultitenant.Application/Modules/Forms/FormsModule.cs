using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Localization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Resources;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Application.Services.ConversationTopics;
using ArquitecturaBaseMultitenant.Application.Services.Messaging;
using ArquitecturaBaseMultitenant.Domain.Forms;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms;

/// <summary>El módulo Formularios (E12): nace con los catálogos; el núcleo nunca lo referencia.</summary>
public static class FormsModule
{
    public static IServiceCollection AddFormsModule(this IServiceCollection services)
    {
        services.AddFormPdfServices();
        services.AddFormEmailActions();
        services.AddFormWhatsAppNotices();
        services.AddOptions<FormsOptions>().BindConfiguration(FormsOptions.SectionName)
            .Validate(FormsOptions.IsValid, "Forms needs at least one file operation per organization, room for one organization in the installation and time limits within the barrier's life.")
            .ValidateOnStart();
        services.AddSingleton<IFeatureDefinitionContributor, FormsFeatureDefinitionContributor>();
        services.AddScoped<IModuleCapabilityContributor, FormsCapabilityContributor>();
        services.AddScoped<IModuleLimitContributor, FormsModuleLimitContributor>();
        AddFormActivation(services);
        services.AddSingleton<IErrorTextSource, FormsErrorTextSource>();
        services.AddSingleton<IAuditTextSource, FormsAuditTextSource>();
        AddCatalogs(services);
        services.AddScoped<FormAuthoringGuard>();
        services.AddScoped<FormAuthoringBuilder>();
        services.AddScoped<FormAuthoringExampleBuilder>();
        services.AddScoped<FormDocumentAuthoringLibraryResolver>();
        services.AddScoped<FormDocumentAuthoringPolicy>();
        services.AddScoped<FormDocumentAuthoringBuilder>();
        services.AddScoped<FormDocumentDraftWriter>();
        services.AddScoped<IFormDocumentAuthoringService, FormDocumentAuthoringService>();
        services.AddScoped<IDurableIdempotencyContributor, FormDocumentDraftIdempotencyContributor>();
        services.AddScoped<IStructuredAuthoring, FormStructuredAuthoring>();
        services.AddScoped<IStructuredAuthoringCreator, FormStructuredAuthoringCreator>();
        services.AddScoped<FormProposalCreator>();
        services.AddScoped<IFormProposalService, FormProposalService>();
        services.AddScoped<IFormReadingEvidenceService, FormReadingEvidenceService>();
        services.AddScoped<IFormTemplateCategoryService, FormTemplateCategoryService>();
        services.AddScoped<IFormTemplateService, FormTemplateService>();
        services.AddScoped<FormTemplateAuditWriter>();
        services.AddScoped<FormTemplateDraftBuilder>();
        services.AddScoped<FormTemplatePublicationPolicy>();
        AddPersonData(services);
        services.AddScoped<FormCatalogFileResolver>();
        services.AddScoped<FormCatalogImportAuthoringPolicy>();
        services.AddScoped<FormCatalogSpreadsheetAuthoringBuilder>();
        services.AddScoped<IAssistantActionSource, FormCatalogActionSource>();
        services.AddScoped<IAssistantActionSource, FormCatalogProposalActionSource>();
        services.AddScoped<IAssistantActionSource, FormPersonDataActionSource>();
        services.AddScoped<IAssistantActionSource, FormDefinitionActionSource>();
        services.AddScoped<IAssistantActionSource, FormSettingsActionSource>();
        services.AddScoped<IAssistantActionSource, FormDocumentActionSource>();
        services.AddScoped<IAssistantActionSource, FormRecordActionSource>();
        services.AddScoped<IAssistantActionSource, FormMissingTopicActionSource>();
        services.AddScoped<IFormDefinitionService, FormDefinitionService>();
        AddFormReads(services);
        services.AddScoped<IFormSettingsService, FormSettingsService>();
        services.AddScoped<IFormRuleService, FormRuleService>();
        services.AddScoped<IFormRuleProposalService, FormRuleProposalService>();
        services.AddScoped<IFormMissingTopicService, FormMissingTopicService>();
        services.AddScoped<IStructuredMissingFormSink, FormMissingTopicSink>();
        services.AddScoped<IFormDocumentReceiveService, FormDocumentReceiveService>();
        services.AddScoped<IStructuredDocumentSink, FormStructuredDocumentSink>();
        services.AddScoped<IStructuredDocumentChoiceSink, FormDocumentChoiceWriter>();
        services.AddScoped<FormDocumentTopicWriter>();
        services.AddScoped<FormDocumentReadingPolicy>();
        services.AddScoped<FormDocumentCandidateBuilder>();
        services.AddScoped<FormDocumentValuePolicy>();
        services.AddScoped<FormDocumentQuotaGuard>();
        services.AddScoped<FormDocumentContentResolver>();
        services.AddScoped<FormDocumentReadingWriter>();
        services.AddScoped<FormDocumentSheetBuilder>();
        services.AddScoped<FormDocumentNoticeIssuer>();
        services.AddScoped<FormAutoLoadGuard>();
        services.AddScoped<FormAutoLoadWriter>();
        services.AddScoped<IStructuredDocumentOfferSource, FormDocumentOfferSource>();
        services.AddScoped<IFormDocumentOfferService, FormDocumentOfferService>();
        services.AddScoped<IFormAutoLoadRowService, FormAutoLoadRowService>();
        services.AddScoped<IFormAutoLoadService, FormAutoLoadService>();
        services.AddScoped<IQueuedMessageConsumer<AutoLoadFormDocument>>(provider => provider.GetRequiredService<IFormAutoLoadService>());
        services.AddScoped<IFormDocumentReadStateService, FormDocumentReadStateService>();
        services.AddScoped<IFormDocumentReclassificationService, FormDocumentReclassificationService>();
        services.AddScoped<IFormDocumentService, FormDocumentService>();
        services.AddScoped<IFormPublishedDocumentRereadService, FormPublishedDocumentRereadService>();
        services.AddScoped<IQueuedMessageConsumer<PreparePublishedFormDocumentRereads>>(provider =>
            provider.GetRequiredService<IFormPublishedDocumentRereadService>());
        services.AddScoped<IQueuedMessageConsumer<ReadFormDocument>>(provider => provider.GetRequiredService<IFormDocumentService>());
        services.AddScoped<IQueuedMessageConsumer<ExtractFormDocument>>(provider => provider.GetRequiredService<IFormDocumentService>());
        services.AddScoped<ConversationTopicWriter<FormMissingTopic>>();
        services.AddScoped<IFormSuggestionService, FormSuggestionService>();
        services.AddScoped<FormSuggestionAccessGuard>();
        services.AddScoped<FormSuggestionRuntimeBuilder>();
        services.AddScoped<IFormTemplateLibraryService, FormTemplateLibraryService>();
        services.AddScoped<FormTemplateCopyCreator>();
        services.AddScoped<FormTemplateRuleSuggestionsBuilder>();
        services.AddScoped<IFormTemplateUseService, FormTemplateUseService>();
        services.AddScoped<IDurableIdempotencyContributor, FormTemplateUseIdempotencyContributor>();
        services.AddScoped<FormRuleAccessGuard>();
        services.AddScoped<FormRuleOptionsBuilder>();
        AddDocumentSettings(services);
        services.AddScoped<FormPrefixResolver>();
        services.AddScoped<FormDraftEditor>();
        services.AddScoped<FormLogicPolicy>();
        services.AddScoped<FormBankEntityResolver>();
        services.AddScoped<FormRecipientFilterPolicy>();
        services.AddScoped<FormDetailBuilder>();
        services.AddScoped<FormListBuilder>();
        services.AddScoped<FormLifecycleWriter>();
        services.AddScoped<FormRetirementBuilder>();
        services.AddScoped<FormDefinitionCopyCreator>();
        services.AddScoped<FormOfferFilterResolver>();
        services.AddScoped<FormOfferBuilder>();
        services.AddScoped<FormPreviewBuilder>();
        services.AddScoped<FormPublicationFiltersPolicy>();
        services.AddScoped<FormPublicationPolicy>();
        services.AddScoped<FormFilePublicationPolicy>();
        services.AddScoped<FormPublicationChannelGuard>();
        services.AddScoped<FormVersionCreator>();
        services.AddWorkContributor<FormsQueuedMessageContributor>();
        services.AddScoped<IFormPublicationExecutionService, FormPublicationExecutionService>();
        services.AddScoped<IQueuedMessageConsumer<ExecuteFormPublication>>(provider =>
            provider.GetRequiredService<IFormPublicationExecutionService>());
        services.AddScoped<FormActionPlanBuilder>();
        services.AddScoped<FormActionTurnWriter>();
        services.AddScoped<FormActionDefinitionResolver>();
        services.AddScoped<FormActionModuleGuard>();
        services.AddScoped<FormActionRoleGuard>();
        services.AddScoped<IFormActionEffect, FormApprovalWriter>();
        services.AddScoped<IFormApprovalService, FormApprovalService>();
        services.AddScoped<FormRecordMutationGuard>();
        services.AddFormRecordCorrections();
        services.AddScoped<IFormRecordVoidService, FormRecordVoidService>();
        services.AddScoped<IFormApprovalQueueService, FormApprovalQueueService>();
        services.AddScoped<FormApprovalAccessGuard>();
        services.AddScoped<FormApprovalNoticeIssuer>();
        services.AddScoped<IPendingItemSource, FormApprovalPendingItems>();
        services.AddScoped<FormActionStallNotifier>();
        services.AddScoped<IFormActionService, FormActionService>();
        services.AddFormRecordWorkflow();
        // El consumidor del turno es el común de Infrastructure (AddOrganizationTurn); el módulo aporta su trabajo (ADR 0080).
        services.AddScoped<IOrganizationTurnWork<ExecuteFormAction>>(provider => provider.GetRequiredService<IFormActionService>());
        services.AddScoped<IQueuedMessageConsumer<ReconcileFormAction>>(provider => provider.GetRequiredService<IFormActionService>());
        services.AddScoped<IQueuedMessageConsumer<NotifyStalledFormAction>>(provider => provider.GetRequiredService<IFormActionService>());
        services.AddScoped<IFormMetaCallQuotaService, FormMetaCallQuotaService>();
        services.AddScoped<IFormPublicationService, FormPublicationService>();
        services.AddScoped<INotificationSource, FormPublicationNotificationSource>();
        services.AddScoped<INotificationSource, FormApprovalsNotificationSource>();
        services.AddScoped<INotificationSource, FormRuleNoticeNotificationSource>();
        services.AddScoped<ILiveNoticeTopicGuard, FormsLiveNoticeGuard>();
        services.AddScoped<FormStructuredResendPolicy>();
        services.AddScoped<ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData.IStructuredFormSource,
            FormStructuredSource>();
        services.AddScoped<FormRecordNumberIssuer>();
        services.AddScoped<FormRecordCardBuilder>();
        services.AddScoped<FormDocumentCaptureWriter>();
        services.AddScoped<FormRecordWriter>();
        services.AddScoped<FormDocumentSignaturePolicy>();
        services.AddScoped<FormDocumentConfirmationPolicy>();
        services.AddScoped<FormDocumentRecordPolicy>();
        services.AddScoped<FormDocumentRecordWriter>();
        services.AddScoped<IFormDocumentRecordService, FormDocumentRecordService>();
        services.AddScoped<IDurableIdempotencyContributor, FormDocumentRecordIdempotencyContributor>();
        services.AddScoped<FormRecordRespondentGuard>();
        services.AddScoped<FormRecordFileWriter>();
        services.AddScoped<ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files.IFileUseContributor, FormsFileUseContributor>();
        services.AddScoped<ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files.IFileUseContributor, FormDocumentFileUseContributor>();
        services.AddScoped<IFormRecordService, FormRecordService>();
        services.AddScoped<IFormEntryService, FormEntryService>();
        services.AddScoped<IFormEntrySubmitService, FormEntrySubmitService>();
        services.AddScoped<FormEntryAccessGuard>();
        services.AddScoped<IDurableIdempotencyContributor, FormEntryIdempotencyContributor>();
        services.AddScoped<FormEntryOptionsResolver>();
        services.AddScoped<IFormRecordQueryService, FormRecordQueryService>();
        services.AddScoped<IFormDocumentQueryService, FormDocumentQueryService>();
        services.AddScoped<FormDocumentDetailBuilder>();
        services.AddScoped<IFormDocumentReviewService, FormDocumentReviewService>();
        services.AddScoped<IFormDocumentLifecycleService, FormDocumentLifecycleService>();
        services.AddScoped<IFormDocumentRetentionService, FormDocumentRetentionService>();
        services.AddScoped<INotificationSource, FormDocumentNotificationSource>();
        AddRecordQueries(services);
        services.AddScoped<FormDocumentCorrectionWriter>();
        services.AddScoped<IFormDashboardService, FormDashboardService>();
        services.AddScoped<FormDashboardBuilder>();
        services.AddScoped<ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData.IStructuredRecordSink,
            FormRecordSink>();
        services.AddScoped<ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData.IStructuredRecordSource,
            FormRecordSource>();
        services.AddScoped<ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal.IAccountDeletionParticipant,
            FormsAccountDeletionParticipant>();
        services.AddScoped<ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal.IAccountDeletionParticipant,
            FormDocumentAccountDeletionParticipant>();
        return services;
    }

    /// <summary>Los datos de las personas (E16), con lo que pasa con ellos cuando termina una membresía o vence una invitación.</summary>
    private static void AddPersonData(IServiceCollection services)
    {
        services.AddScoped<IFormPersonDataService, FormPersonDataService>();
        services.AddScoped<FormPersonDataEditor>();
        services.AddScoped<FormPersonDataValueEditor>();
        foreach (var kind in FormPersonDataReceipts.Kinds)
            services.AddScoped<IDurableIdempotencyContributor>(provider => new FormPersonDataReplayContributor(kind,
                provider.GetRequiredService<IIdempotentRequestContext>(), provider.GetRequiredService<IFormPersonDataReader>()));
        services.AddScoped<IAssistantActionWriteGuard, FormPersonDataWriteGuard>();
        services.AddScoped<IMembershipEndParticipant, FormsMembershipEndParticipant>();
        services.AddScoped<IMembershipRetentionParticipant, FormsMembershipRetentionParticipant>();
    }

    private static void AddFormReads(IServiceCollection services)
    {
        services.AddScoped<IReadCapabilitySource, FormReadSource>();
        services.AddScoped<IReadCapabilitySource, FormRecordReadSource>();
        services.AddScoped<IReadCapabilitySource, FormApprovalReadSource>();
    }

    private static void AddRecordQueries(IServiceCollection services)
    {
        services.AddScoped<FormExportAccessGuard>();
        services.AddScoped<IFormRecordExportService, FormRecordExportService>();
        services.AddScoped<FormRecordQueryResolver>();
        services.AddScoped<IFormSubmissionReportPolicy, FormSubmissionReportPolicy>();
        services.AddScoped<FormRecordSheetBuilder>();
        services.AddScoped<FormRecordFiltersPolicy>();
        services.AddScoped<FormRecordRespondentResolver>();
        services.AddScoped<FormRecordRowBuilder>();
        services.AddScoped<FormRecordFacetsBuilder>();
        services.AddScoped<FormRecordDetailBuilder>();
    }

    private static void AddFormActivation(IServiceCollection services)
    {
        services.AddScoped<IModuleActivationObserver, FormsModuleActivationObserver>();
        services.AddScoped<FormActivationWriter>();
        services.AddScoped<IFormActivationService, FormActivationService>();
        services.AddScoped<IQueuedMessageConsumer<ResumeFormActivation>>(provider => provider.GetRequiredService<IFormActivationService>());
    }

    private static void AddDocumentSettings(IServiceCollection services)
    {
        services.AddScoped<FormSettingsResolver>();
        services.AddScoped<IDurableIdempotencyContributor, FormSettingsUpdateIdempotencyContributor>();
        services.AddScoped<IFormFileLimitPolicy>(provider => provider.GetRequiredService<FormSettingsResolver>());
        services.AddScoped<IFormDocumentRetentionPolicy>(provider => provider.GetRequiredService<FormSettingsResolver>());
    }

    private static void AddCatalogs(IServiceCollection services)
    {
        AddFolders(services);
        AddResourceIcons(services);
        services.AddScoped<IFormCatalogService, FormCatalogService>();
        services.AddScoped<FormCatalogDeletionAccessGuard>();
        services.AddScoped<IFormCatalogDeletionService, FormCatalogDeletionService>();
        services.AddScoped<FormCatalogCreator>();
        services.AddScoped<FormCatalogItemEditor>();
        services.AddScoped<FormCatalogFieldEditor>();
        services.AddScoped<FormCatalogPositionGuard>();
        services.AddScoped<FormCatalogPositionEditor>();
        services.AddScoped<IFormCatalogSourceService, FormCatalogSourceService>();
        services.AddScoped<FormCatalogFiltersPolicy>();
        services.AddScoped<FormCatalogFieldValuePolicy>();
        services.AddScoped<FormCatalogFieldOptionPolicy>();
        services.AddScoped<FormCatalogFieldChangePolicy>();
        services.AddScoped<FormCatalogPreviewBuilder>();
        services.AddScoped<FormCatalogPresentationBuilder>();
        services.AddScoped<FormCatalogResponseBuilder>();
        services.AddScoped<IFormCatalogImportService, FormCatalogImportService>();
    }

    /// <summary>El exportador publica el contrato sin habilitar escrituras. La edición y el canal se abren por configuración.</summary>
    public static IServiceCollection AddFormsModule(this IServiceCollection services, bool isOpenApiExporter, FormsOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var icons = new FormIconAvailability(options.IconEditingEnabled && !isOpenApiExporter, options.IconsInWhatsApp);
        services.AddSingleton(icons);
        if (isOpenApiExporter || icons.EditingEnabled)
        {
            services.AddScoped<IAssistantActionSource, FormIconActionSource>();
            services.AddScoped<IAssistantActionWriteGuard, FormIconWriteGuard>();
            services.AddScoped<IAssistantActionWriteGuard, CatalogIconWriteGuard>();
        }
        return services.AddFormsModule();
    }

    private static void AddResourceIcons(IServiceCollection services)
    {
        services.TryAddSingleton(new FormIconAvailability(false));
        services.AddScoped<FormReaderAccessResolver>();
        services.AddScoped<IFormIconService, FormIconService>();
    }

    private static void AddFolders(IServiceCollection services)
    {
        services.AddScoped<IFormFolderService, FormFolderService>();
        services.AddScoped<IFormFolderQueryService, FormFolderQueryService>();
        services.AddScoped<IFormFolderAssignmentService, FormFolderAssignmentService>();
        services.AddScoped<IDurableIdempotencyContributor, FormFolderCreateIdempotencyContributor>();
        services.AddScoped<IDurableIdempotencyContributor, FormDocumentReopenReplayContributor>();
        foreach (var kind in FormEditReceipts.Kinds)
            services.AddScoped<IDurableIdempotencyContributor>(provider => new FormEditReplayContributor(kind,
                provider.GetRequiredService<IIdempotentRequestContext>(), provider.GetRequiredService<IFormFolderReader>(),
                provider.GetRequiredService<IFormCatalogReader>()));
        services.AddScoped<FormTemplateFolderWriter>();
        services.AddScoped<IAssistantActionSource, FormFolderActionSource>();
        services.AddScoped<IReadCapabilitySource, FormFolderReadSource>();
        services.AddScoped<IReadCapabilitySource, FormManagementReadSource>();
        services.AddScoped<IReadCapabilitySource, FormMissingTopicReadSource>();
        services.AddScoped<IAssistantScreenSource, FormScreenSource>();
    }
}
