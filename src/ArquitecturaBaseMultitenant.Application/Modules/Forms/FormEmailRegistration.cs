using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms;

/// <summary>Registra la acción «Enviar un correo» de las reglas de un formulario y su seguimiento.</summary>
internal static class FormEmailRegistration
{
    internal static void AddFormEmailActions(this IServiceCollection services)
    {
        services.AddScoped<FormEmailRecipientBuilder>();
        services.AddScoped<FormEmailNoticeIssuer>();
        services.AddScoped<FormRuleMessageBuilder>();
        services.AddScoped<FormEmailActionNotifier>();
        services.AddScoped<IFormActionEffect>(provider => provider.GetRequiredService<FormEmailActionNotifier>());
        services.AddScoped<IFormActionRecipientRetryChannel>(provider => provider.GetRequiredService<FormEmailActionNotifier>());
        services.AddScoped<IOutboxRetentionParticipant, FormEmailRetentionParticipant>();
        services.AddScoped<IOutboxDeliveryObserver, FormEmailDeliveryObserver>();
        services.AddScoped<IStructuredNoticeDeliveryGuard, FormNoticeDeliveryGuard>();
    }
}
