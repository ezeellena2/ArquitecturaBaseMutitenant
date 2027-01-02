using ArquitecturaBaseMultitenant.Application.Interfaces.Services;

namespace ArquitecturaBaseMultitenant.Api.AssistantActions;

/// <summary>Registra el guardado común y los escritores del núcleo. Cada módulo registra los suyos y se van con él.</summary>
internal static class AssistantActionsRegistration
{
    internal static IServiceCollection AddAssistantActionWriters(this IServiceCollection services)
    {
        services.AddScoped<ActionSaveInvoker>();
        services.AddScoped<IAssistantActionSaveInvoker, AssistantActionSaveInvoker>();
        services.AddScoped<IAssistantActionWriter, RoleActionWriter>();
        services.AddScoped<IAssistantActionWriter, OrganizationUserActionWriter>();
        services.AddScoped<IAssistantActionWriter, OrganizationUserAccessActionWriter>();
        services.AddScoped<IAssistantActionWriter, ModuleActionWriter>();
        return services;
    }
}
