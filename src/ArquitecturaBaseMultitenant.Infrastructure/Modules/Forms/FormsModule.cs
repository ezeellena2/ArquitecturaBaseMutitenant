using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Readers;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Repositories;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using ArquitecturaBaseMultitenant.Infrastructure.Reports;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms;

/// <summary>
/// Los adaptadores de Formularios (E12): la persistencia de los catálogos, la barrera de sus operaciones de archivo (C11), la
/// planilla de importar y exportar (C8) y el Excel de las respuestas (E15, B8).
/// </summary>
public static class FormsModule
{
    /// <summary>La cola de las acciones y los documentos (KAN-427): la escucha su oyente y la mira el rescate antes de reencolar.</summary>
    internal const string ActionQueue = "forms";

    /// <summary>La cola de las publicaciones, que pueden tardar media hora con Meta lento (KAN-699): no frena a <see cref="ActionQueue"/>.</summary>
    internal const string PublicationQueue = "formpublications";

    public static IServiceCollection AddFormsModule(this IServiceCollection services)
    {
        services.AddFormPdfInfrastructure();
        services.AddScoped<IFormActionRecipientRepository, FormActionRecipientRepository>();
        services.AddSingleton<IPersistenceModelContributor, FormsModelContributor>();
        services.AddScoped<IModuleDataSeedContributor, FormBankEntitySeed>();
        services.AddScoped<IFormBankEntityReader, FormBankEntityReader>();
        AddCatalogs(services);
        services.AddScoped<IFormDocumentRepository, FormDocumentRepository>();
        services.AddScoped<IFormPublishedDocumentRereadReader, FormPublishedDocumentRereadReader>();
        services.AddScoped<IFormDocumentFileReader, FormDocumentFileReader>();
        services.AddScoped<IFormDocumentTextExtractor, FormDocumentTextExtractor>();
        services.AddScoped<IFormTemplateRepository, FormTemplateRepository>();
        services.AddScoped<IFormTemplateReader, FormTemplateReader>();
        services.AddReportDataset<FormCatalogDatasetSource>();
        services.AddReportDataset<FormSubmissionDatasetSource>();
        services.AddScoped<IFormPersonDataRepository, FormPersonDataRepository>();
        services.AddScoped<IFormPersonDataReader, FormPersonDataReader>();
        services.AddScoped<IFormDefinitionRepository, FormDefinitionRepository>();
        services.AddScoped<IFormAuthoringOutcomeRepository, FormAuthoringOutcomeRepository>();
        services.AddScoped<IFormAuthoringReader, FormAuthoringReader>();
        AddSettings(services);
        services.AddScoped<IFormDocumentRetentionRepository, FormDocumentRetentionRepository>();
        services.AddScheduledJob<Retention.FormDocumentRetentionJob>();
        services.AddScoped<IFormPublicationRepository, FormPublicationRepository>();
        services.AddScoped<IFormRecordRepository, FormRecordRepository>();
        services.AddScoped<IFormActionRepository, FormActionRepository>();
        services.AddScoped<IFormApprovalRepository, FormApprovalRepository>();
        services.AddScoped<IFormApprovalReader, FormApprovalReader>();
        services.AddScoped<IFormDocumentReviewReader, FormDocumentReviewReader>();
        services.AddScoped<IFormDocumentRecordReader, FormDocumentRecordReader>();
        services.AddScoped<IFormAutoLoadHistoryReader, FormAutoLoadHistoryReader>();
        services.AddScoped<IFormReadingEvidenceReader, FormReadingEvidenceReader>();
        services.AddScoped<IFormDocumentCorrectionRepository, FormDocumentCorrectionRepository>();
        services.AddScoped<IFormRecordWorkflowReader, FormRecordWorkflowReader>();
        services.AddScoped<IFormActionDeliveryEventRepository, FormActionDeliveryEventRepository>();
        services.AddScoped<IFormRuleNoticeReader, FormRuleNoticeReader>();
        services.AddScoped<IFormDocumentCaptureFileReader, FormDocumentCaptureFileReader>();
        services.AddScoped<IFormRecordFileReader, FormRecordFileReader>();
        services.AddScoped<IFormRecordFileRepository, FormRecordFileRepository>();
        services.AddScoped<IFormsAccountDeletionCleanupRepository, FormsAccountDeletionCleanupRepository>();
        services.AddScoped<FormReader>();
        services.AddScoped<IFormReader>(provider => provider.GetRequiredService<FormReader>());
        services.AddScoped<IConversationAgentFormReader>(provider => provider.GetRequiredService<FormReader>());
        services.AddScoped<IFormRuleRepository, FormRuleRepository>();
        services.AddScoped<IFormMissingTopicRepository, FormMissingTopicRepository>();
        services.AddScoped<IConversationTopicStore<FormMissingTopic>>(provider => provider.GetRequiredService<IFormMissingTopicRepository>());
        services.AddScoped<IConversationTopicActionReader<FormMissingTopic>, ConversationTopicActionReader<FormMissingTopic>>();
        services.AddScoped<IFormSuggestionRepository, FormSuggestionRepository>();
        services.AddScoped<IFormEntryReader, FormEntryReader>();
        services.AddScoped<IFormTemplateLibraryReader, FormTemplateLibraryReader>();
        services.AddScoped<IFormTemplateSuggestionReader, FormTemplateSuggestionReader>();
        services.AddScoped<IFormTemplateUsageRepository, FormTemplateUsageRepository>();
        services.AddScoped<IFormRecordActionReader, FormRecordActionReader>();
        AddRecordReaders(services);
        services.AddScoped<IFormDocumentReader, FormDocumentReader>();
        services.AddScoped<IFormDocumentActionReader, FormDocumentActionReader>();
        services.AddScoped<IFormRecordCardFileReader>(provider => provider.GetRequiredService<FormRecordReader>());
        services.AddScoped<IFormDashboardSettingsRepository, FormDashboardSettingsRepository>();
        AddBackgroundWork(services);
        services.AddSingleton<IFormCatalogSpreadsheet, FormCatalogSpreadsheet>();
        services.AddSingleton<IFormRecordSpreadsheet, FormRecordSpreadsheet>();
        // La barrera abre su propia conexión, fuera de la transacción del servicio, como la reserva idempotente.
        services.AddScoped<IFormWorkLease>(provider => new FormWorkLeaseStore(
            provider.GetRequiredService<DatabaseConnections>().App,
            provider.GetRequiredService<ITenantContext>(), provider.GetRequiredService<TimeProvider>(),
            provider.GetRequiredService<IOptions<FormsOptions>>(), provider.GetRequiredService<ILogger<FormWorkLeaseStore>>()));
        return services;
    }

    private static void AddSettings(IServiceCollection services)
    {
        services.AddScoped<IFormSettingsReader, FormSettingsReader>();
        services.AddScoped<IFormSettingsActionReader, FormSettingsActionReader>();
        services.AddScoped<IFormSettingsRepository, FormSettingsRepository>();
    }

    private static void AddRecordReaders(IServiceCollection services)
    {
        services.AddScoped<FormRecordReader>();
        services.AddScoped<IFormOwnSubmissionReader, FormOwnSubmissionReader>();
        services.AddScoped<IFormRecordReader>(provider => provider.GetRequiredService<FormRecordReader>());
    }

    /// <summary>Los oyentes de las colas de Formularios, el corredor de las publicaciones y sus rescates.</summary>
    private static void AddBackgroundWork(IServiceCollection services)
    {
        services.AddQueuedMessageListener(
            PublicationQueue,
            1,
            static provider => provider.GetRequiredService<IOptions<FormsOptions>>().Value.PublicationWorkerEnabled);
        services.AddQueuedMessageListener(
            ActionQueue,
            2,
            static provider => provider.GetRequiredService<IOptions<FormsOptions>>().Value.ActionWorkerEnabled);
        services.AddSingleton<FormPublicationRunner>();
        services.AddSingleton<IFormPublicationRunner>(provider => provider.GetRequiredService<FormPublicationRunner>());
        services.AddScoped<IBackgroundSafetyNetParticipant, FormPublicationSafetyNetParticipant>();
        services.AddScoped<IBackgroundSafetyNetParticipant, FormActionSafetyNetParticipant>();
        services.AddOrganizationTurn<Application.Modules.Forms.Models.ExecuteFormAction>();
    }

    private static void AddCatalogs(IServiceCollection services)
    {
        services.AddScoped<IFormCatalogRepository, FormCatalogRepository>();
        services.AddScoped<IFormCatalogReader, FormCatalogReader>();
        services.AddScoped<IFormCatalogDeletionReader, FormCatalogDeletionReader>();
        services.AddScoped<IFormCatalogProposalReader, FormCatalogProposalReader>();
        services.AddScoped<IFormFolderRepository, FormFolderRepository>();
        services.AddScoped<IFormFolderReader, FormFolderReader>();
    }
}
