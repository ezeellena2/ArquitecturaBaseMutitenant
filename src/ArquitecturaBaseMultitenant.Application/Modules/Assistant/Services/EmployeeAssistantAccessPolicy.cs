using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>Comprueba la habilitación del canal y las reglas vigentes del Asistente para el actor de la organización.</summary>
internal sealed class EmployeeAssistantAccessPolicy(ICurrentUser user, ITenantContext tenant,
    IAssistantSettingsReader settings, AssistantAccessPolicy access, IOptions<AssistantOptions> options) : IEmployeeAssistantAccess
{
    public async Task<bool> CanUseAsync(Guid userId, CancellationToken ct) =>
        options.Value.Channel.PersonQuestionsEnabled && userId != Guid.Empty && user.UserId == userId && tenant.TenantId is { } organization
        && await access.ForBusinessDiscoveryAsync(ct) is { } grants && grants.TenantId == organization
        && await settings.FindOrganizationAsync(ct) is { EmployeeWhatsAppEnabled: true }
        && user.UserId == userId && tenant.TenantId == organization;
}
