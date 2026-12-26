using ArquitecturaBaseMultitenant.Application.Configuration.Invitations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Invitations;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Application.Services.Invitations;

/// <summary>Registra las invitaciones (emitir, mostrar, aceptar, registrar su vencimiento y purgarlas), con sus opciones.</summary>
internal static class InvitationsRegistration
{
    internal static IServiceCollection AddInvitations(this IServiceCollection services)
    {
        services.AddOptions<InvitationOptions>()
            .BindConfiguration(InvitationOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddScoped<InvitationIssuer>();
        services.AddScoped<InvitationIssuingGuard>();
        services.AddScoped<InvitationDeliveryIssuer>();
        services.AddScoped<IInvitationService, InvitationService>();
        services.AddScoped<InvitationPreviewBuilder>();
        services.AddScoped<InvitationPreviewResolver>();
        services.AddScoped<InvitationAcceptanceResolver>();
        services.AddScoped<InvitationAcceptanceGuard>();
        services.AddScoped<InvitationIdentityDefaultsResolver>();
        services.AddScoped<InvitationAccountRegistrar>();
        services.AddScoped<InvitationAcceptanceWriter>();
        services.AddScoped<LoginInvitationAcceptanceWriter>();
        services.AddScoped<InvitationSessionRestorer>();
        services.AddScoped<InvitationExpiryWriter>();
        services.AddScoped<ExpiredInvitationRemover>();
        services.AddScoped<IInvitationExpiryService, InvitationExpiryService>();
        services.AddScoped<IQueuedMessageConsumer<CheckInvitationExpiries>>(provider => provider.GetRequiredService<IInvitationExpiryService>());
        services.AddSingleton<IQueuedMessageContributor, InvitationQueuedMessageContributor>();
        services.AddScoped<IInvitationRetentionService, InvitationRetentionService>();
        return services;
    }
}
