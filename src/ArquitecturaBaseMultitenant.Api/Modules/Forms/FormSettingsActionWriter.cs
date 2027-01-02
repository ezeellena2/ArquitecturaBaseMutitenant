using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms;

/// <summary>Entrega una confirmación estable de la edición por botón. MCP conserva su respuesta con versión.</summary>
internal sealed class FormSettingsActionWriter(IFormSettingsService service, ITenantContext tenant) : IAssistantActionWriter
{
    public IReadOnlyList<string> SaveRoutes { get; } = ["PUT api/organization/forms/settings"];

    public async Task<Result<AssistantActionWriteResult>> WriteAsync(object request, CancellationToken ct)
    {
        if (request is not UpdateFormSettingsRequest update)
            throw new InvalidOperationException("Unknown Forms settings save request.");
        var tenantId = tenant.RequiredTenantId;
        var result = await service.UpdateOrganizationAsync(update, ct);
        return result.IsFailure ? result.Error : AssistantActionWriteResult.FromReceipt(FormSettingsWriteReceipts.Saved(tenantId));
    }
}
