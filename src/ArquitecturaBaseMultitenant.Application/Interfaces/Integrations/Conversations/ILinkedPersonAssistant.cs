using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;

/// <summary>El consumidor entra como la persona vinculada antes de preguntar o recuperar su respuesta privada.</summary>
public interface ILinkedPersonAssistant
{
    Task<Result<LinkedPersonTurn>> AskAsync(LinkedPersonQuestion question, CancellationToken ct);
    Task<Result<LinkedPersonAnswer>> ReadAsync(LinkedPersonTurn turn, CancellationToken ct);
}
