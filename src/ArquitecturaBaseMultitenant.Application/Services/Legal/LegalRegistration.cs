using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Application.Services.Legal;

/// <summary>Registra los documentos legales y su aceptación, la baja de la cuenta y la regla de la última Dueña.</summary>
internal static class LegalRegistration
{
    internal static IServiceCollection AddLegal(this IServiceCollection services)
    {
        services.AddScoped<ILastTenantAdminGuard, LastTenantAdminGuard>();
        services.AddScoped<IAccountDeletionParticipant, MembershipDeletionParticipant>();
        services.AddScoped<IAccountDeletionParticipant, PersonalSpaceDeletionParticipant>();
        services.AddScoped<IAccountDeletionParticipant, RecoveryDeletionParticipant>();
        services.AddScoped<ILegalService, LegalService>();
        services.AddScoped<ILegalAcceptanceService, LegalAcceptanceService>();
        services.AddScoped<LegalAcceptanceGuard>();
        services.AddScoped<LegalAcceptanceWriter>();
        services.AddScoped<IDataExportService, DataExportService>();
        services.AddScoped<IDataExportProcessingService, DataExportProcessingService>();
        services.AddScoped<IDataExportPreparationService, DataExportPreparationService>();
        services.AddScoped<DataExportWriter>();
        services.AddScoped<DataExportNotifier>();
        services.AddScoped<IEmailDispatchPolicy, DataExportDeliveryPolicy>();
        services.AddScoped<DataExportFileUseContributor>();
        services.AddScoped<IFileUseContributor>(provider => provider.GetRequiredService<DataExportFileUseContributor>());
        services.AddScoped<IAccountDeletionParticipant, DataExportDeletionParticipant>();
        services.AddScoped<IQueuedMessageConsumer<PrepareDataExport>>(provider => provider.GetRequiredService<IDataExportProcessingService>());
        services.AddScoped<IQueuedMessageConsumer<ExpireDataExport>>(provider => provider.GetRequiredService<IDataExportProcessingService>());
        services.AddScoped<IAccountDeletionService, AccountDeletionService>();
        services.AddScoped<AccountDeletionRequester>();
        services.AddScoped<AccountDeletionScheduler>();
        services.AddScoped<AccountDeletionNotifier>();
        services.AddScoped<AccountDeletionCanceller>();
        services.AddScoped<AccountDeletionSessionRestorer>();
        services.AddScoped<IAccountDeletionProcessingService, AccountDeletionProcessingService>();
        services.AddScoped<IAccountDeletionTriggerService, AccountDeletionTriggerService>();
        services.AddScoped<IQueuedMessageConsumer<ProcessAccountDeletion>>(provider => provider.GetRequiredService<IAccountDeletionTriggerService>());
        services.AddSingleton<IQueuedMessageContributor, LegalQueuedMessageContributor>();
        services.AddScoped<AccountDeletionProcessor>();
        services.AddScoped<AccountDeletionCancelIssuer>();
        return services;
    }
}
