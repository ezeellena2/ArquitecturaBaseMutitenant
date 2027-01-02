using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms;

/// <summary>Registra el recorrido de una respuesta con reglas y la novedad que deja su decisión.</summary>
internal static class FormRecordWorkflowRegistration
{
    internal static void AddFormRecordWorkflow(this IServiceCollection services)
    {
        services.AddScoped<INoticeHistorySource, FormDecisionNoticeHistorySource>();
        services.AddScoped<FormRuleReferenceGuard>();
        services.AddScoped<FormActionRetryGuard>();
        services.AddScoped<FormActionDeliveryHistoryWriter>();
        services.AddScoped<IFormActionRetryService, FormActionRetryService>();
        services.AddScoped<FormRecordWorkflowBuilder>();
        services.AddScoped<IFormRecordWorkflowService, FormRecordWorkflowService>();
    }
}
