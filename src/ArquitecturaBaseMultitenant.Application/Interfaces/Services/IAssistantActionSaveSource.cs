using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Services;

/// <summary>Una fuente de acciones que también devuelve el pedido validado para que un adaptador de MCP lo guarde.</summary>
public interface IAssistantActionSaveSource : IAssistantActionSource
{
    Task<Result<AssistantActionSaveRequest>> ValidateAsync(AssistantActionResolution resolution, uint? expectedVersion,
        CancellationToken cancellationToken);
}

/// <summary>El mismo pedido de la ruta HTTP y la empresa a la que aplica, cuando la acción resuelve una.</summary>
public sealed record AssistantActionSaveRequest(object Request, Guid? CompanyId = null);
