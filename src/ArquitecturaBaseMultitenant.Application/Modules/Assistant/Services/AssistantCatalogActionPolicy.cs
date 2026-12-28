using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Actions;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Resources;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>Distingue las acciones ofrecidas globalmente de las calificadas para el modelo activo del acceso.</summary>
internal sealed class AssistantCatalogActionPolicy(AssistantActionQualifications qualifications,
    IAssistantSettingsReader settings, IAssistantModelReader models)
{
    internal async Task<string?> ActiveModelAsync(Access access, bool global, CancellationToken ct)
    {
        if (global || qualifications.Rows.Count == 0) return null;
        var organization = access == Access.Business ? await settings.FindOrganizationAsync(ct) : null;
        var id = organization?.ModelId ?? (await settings.FindPlatformAsync(ct)).DefaultModelId;
        return (await models.ListAllAsync(ct)).FirstOrDefault(model => model.Id == id && model.IsActive)?.ProviderModelId;
    }

    internal string? Exclusion(AssistantCatalogEntry entry, Access access, bool global, string? model)
    {
        var reason = entry.Exposure.ExclusionReason(CapabilityChannel.Assistant, access);
        if (reason is not null || entry.Action is not { } action) return reason;
        if (global ? qualifications.IsOffered(action) : model is not null && qualifications.IsQualified(action, model))
            return null;
        return AssistantTexts.Get(access == Access.Platform || global ? "Catalog.Unqualified" : "Catalog.NotYet");
    }
}
