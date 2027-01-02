using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Api.AssistantActions;

/// <summary>Pide un módulo con el servicio de la pantalla. Cancelar el pedido se confirma solo en la pantalla.</summary>
internal sealed class ModuleActionWriter(IOrganizationModuleService service) : IAssistantActionWriter
{
    public IReadOnlyList<string> SaveRoutes { get; } = ["POST api/organization/modules/{key}/requests"];

    public async Task<Result<AssistantActionWriteResult>> WriteAsync(object request, CancellationToken ct)
    {
        if (request is not RequestModuleActionRequest module)
            throw new InvalidOperationException("Unknown module save request.");
        var result = await service.RequestAsync(module.Key, ct);
        return result.IsFailure ? result.Error
            : AssistantActionWriteResult.FromReceipt(ActionWriteReceipts.ModuleRequested(result.Value.Id));
    }
}
