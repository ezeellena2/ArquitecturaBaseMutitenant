using ArquitecturaBaseMultitenant.Application.Configuration.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Application.Services.Messaging;

/// <summary>Registra el despacho del outbox y los topes de correo (ADR 0063), con sus opciones.</summary>
internal static class MessagingRegistration
{
    /// <summary>El mismo aporte declara sus funciones y los mensajes que las sostienen.</summary>
    internal static void AddWorkContributor<TContributor>(this IServiceCollection services)
        where TContributor : class, IQueuedMessageContributor, IWorkFunctionContributor
    {
        services.AddSingleton<TContributor>();
        services.AddSingleton<IQueuedMessageContributor>(provider => provider.GetRequiredService<TContributor>());
        services.AddSingleton<IWorkFunctionContributor>(provider => provider.GetRequiredService<TContributor>());
    }

    internal static IServiceCollection AddMessaging(this IServiceCollection services)
    {
        services.AddOptions<OutboxOptions>()
            .BindConfiguration(OutboxOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.TryAddScoped<UnavailableServiceNoticeSender>();
        services.TryAddScoped<IServiceNoticeAvailability>(provider => provider.GetRequiredService<UnavailableServiceNoticeSender>());
        services.TryAddScoped<IServiceNoticeSender>(provider => provider.GetRequiredService<UnavailableServiceNoticeSender>());
        services.AddScoped<IOutboxValidityPolicy, OutboxValidityPolicy>();
        services.AddScoped<IOutboxDispatchService, OutboxDispatchService>();
        services.AddScoped<IOutboxDrainService, OutboxDrainService>();
        services.AddScoped<IQueuedMessageConsumer<DrainOutbox>>(provider =>
            provider.GetRequiredService<IOutboxDrainService>());
        services.AddWorkContributor<MessagingQueuedMessageContributor>();
        services.AddScoped<IOutboxRetentionService, OutboxRetentionService>();
        services.AddScoped<OrganizationTurnIssuer>();
        services.AddOptions<EmailQuotaOptions>()
            .BindConfiguration(EmailQuotaOptions.SectionName)
            .ValidateDataAnnotations()
            .Validate(quotas => quotas.HasRoomForCodes,
                "Email:Quotas:DailyInvitationReserve must be lower than Email:Quotas:DailyLimit.")
            .ValidateOnStart();
        services.AddScoped<MessageQuotaGuard>();
        services.AddScoped<EmailQuotaGuard>();
        // Es la admisión del canal de correo: LoginCodeIssuer la llama al emitir cada código por correo.
        services.AddScoped<ILoginCodeAdmission>(provider => provider.GetRequiredService<EmailQuotaGuard>());
        // Y la de las invitaciones por correo: InvitationIssuer la llama al emitir cada una (B9).
        services.AddScoped<IInvitationAdmission>(provider => provider.GetRequiredService<EmailQuotaGuard>());
        return services;
    }
}
