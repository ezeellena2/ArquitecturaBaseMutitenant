using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Configuration.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Application.Services.Platform;

/// <summary>Registra los casos de uso de Plataforma.</summary>
internal static class PlatformRegistration
{
    internal static IServiceCollection AddPlatform(this IServiceCollection services)
    {
        services.AddScoped<IReadCapabilitySource, PlatformOrganizationReadSource>();
        services.AddScoped<IAssistantActionSource, PlatformTenantActionSource>();
        services.AddScoped<IReadCapabilitySource, PlatformModuleReadSource>();
        services.AddScoped<IReadCapabilitySource, PlatformAccountReadSource>();
        services.AddScoped<IReadCapabilitySource, PlatformRecoveryReadSource>();
        services.AddScoped<IReadCapabilitySource, PlatformSecurityReadSource>();
        services.AddScoped<IAssistantScreenSource, PlatformScreenSource>();
        AddPlatformSettings(services);
        AddPlatformWork(services);
        services.AddScoped<IPlatformFeatureService, PlatformFeatureService>();
        services.AddScoped<PlatformFeatureListBuilder>();
        services.AddScoped<PlatformFeatureWriter>();
        services.AddScoped<ITenantAdministrationService, TenantAdministrationService>();
        services.AddScoped<PlatformTenantStateWriter>();
        services.AddScoped<PlatformAuditWriter>();
        services.AddScoped<PlatformTenantNotifier>();
        services.AddScoped<ModuleRequestNotifier>();
        services.AddScoped<IPlatformScopeAccessService, PlatformScopeAccessService>();
        services.AddScoped<IPlatformPublicSiteService, PlatformPublicSiteService>();
        services.AddScoped<PlatformPublicSiteWriter>();
        services.AddScoped<IPlatformDomainService, PlatformDomainService>();
        services.AddScoped<IPlatformAccountService, PlatformAccountService>();
        services.AddScoped<IPlatformAccountStateService, PlatformAccountStateService>();
        services.AddScoped<IPlatformAccountDeletionService, PlatformAccountDeletionService>();
        services.AddScoped<IPlatformModuleService, PlatformModuleService>();
        services.AddScoped<IPlatformModuleRequestService, PlatformModuleRequestService>();
        services.AddScoped<IPlatformModuleRequestDecisionService, PlatformModuleRequestDecisionService>();
        services.AddScoped<ModuleRequestDecisionWriter>();
        services.AddScoped<ModuleRequestPeriodPolicy>();
        services.AddScoped<IPlatformRecoveryService, PlatformRecoveryService>();
        services.AddScoped<IPlatformRecoveryDecisionService, PlatformRecoveryDecisionService>();
        services.AddScoped<PlatformRecoveryNotifier>();
        services.AddScoped<IPlatformOperatorInvitationService, PlatformOperatorInvitationService>();
        services.AddScoped<IPlatformOperatorService, PlatformOperatorService>();
        services.AddScoped<IPlatformReauthenticationService, PlatformReauthenticationService>();
        services.AddScoped<IPlatformAuthenticatorService, PlatformAuthenticatorService>();
        services.AddScoped<PlatformOperatorProvisioner>();
        services.AddScoped<PlatformOperatorInvitationNotifier>();
        services.AddScoped<IPlatformAuditService, PlatformAuditService>();
        services.AddScoped<IPlatformLegalService, PlatformLegalService>();
        services.AddScoped<PlatformOperatorGuard>();
        services.AddScoped<PlatformAccessNotifier>();
        services.AddScoped<PlatformOperatorAccessRemover>();
        services.AddScoped<PlatformDelegationGuard>();
        services.AddScoped<PlatformActionGuard>();
        services.AddScoped<PlatformTenantSlugResolver>();
        services.AddScoped<PlatformTenantCreator>();
        services.AddScoped<PlatformTenantActivator>();
        return services;
    }

    // Los horarios, lo trabado y las intervenciones sobre un caso.
    private static void AddPlatformWork(IServiceCollection services)
    {
        services.AddScoped<IReadCapabilitySource, PlatformJobReadSource>();
        services.AddScoped<IAssistantScreenSource, PlatformJobScreenSource>();
        services.AddScoped<IAssistantActionSource, PlatformJobActionSource>();
        services.AddScoped<IScheduledJobRunService, ScheduledJobRunService>();
        services.AddScoped<IPlatformScheduledJobService, PlatformScheduledJobService>();
        services.AddScoped<IWorkSummaryReader, WorkSummaryBuilder>();
        services.AddScoped<IPlatformStuckWorkService, PlatformStuckWorkService>();
        services.AddScoped<IPlatformJobScheduleService, PlatformJobScheduleService>();
        services.AddScoped<IQueuedMessageConsumer<ApplyScheduledJobs>>(provider => provider.GetRequiredService<IPlatformJobScheduleService>());
        services.AddScoped<PlatformWorkAuditWriter>();
        services.AddScoped<IPlatformWorkCaseService, PlatformWorkCaseService>();
        services.AddScoped<IPlatformWorkInterventionService, PlatformWorkInterventionService>();
        services.AddScoped<WorkCaseScopeVerifier>();
        services.AddScoped<WorkCaseResolver>();
        services.AddScoped<WorkCaseFollowUpBuilder>();
        services.AddScoped<IDurableIdempotencyContributor, WorkScopeReplayVerifier>();
    }

    private static void AddPlatformSettings(IServiceCollection services)
    {
        services.AddScoped<IPlatformSettingsService, PlatformSettingsService>();
        services.AddScoped<PlatformSettingsAuditWriter>();
        services.AddScoped<JiraConnectionGuard>();
        services.AddScoped<IJiraConnectionService, JiraConnectionService>();
        services.AddScoped<OpenRouterConnectionGuard>();
        services.AddScoped<IOpenRouterConnectionService, OpenRouterConnectionService>();
        services.AddScoped<IRateLimitService, RateLimitService>();
        services.AddOptions<RateLimitOptions>().BindConfiguration(RateLimitOptions.SectionName)
            .ValidateDataAnnotations().ValidateOnStart();
    }
}
