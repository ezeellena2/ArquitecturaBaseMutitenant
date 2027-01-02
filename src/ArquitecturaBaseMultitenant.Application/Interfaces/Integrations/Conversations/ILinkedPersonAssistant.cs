using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;

/// <summary>El consumidor entra como la persona vinculada antes de preguntar o recuperar su respuesta privada.</summary>
public interface ILinkedPersonAssistant
{
    Task<Result<LinkedPersonTurn>> AskAsync(LinkedPersonQuestion question, CancellationToken ct);
    Task<Result<LinkedPersonAnswer>> ReadAsync(LinkedPersonTurn turn, CancellationToken ct);

    // El canal vuelve a autorizar antes de la última lectura de permisos. No puede ampliar el alcance.
    internal Task<Result<LinkedPersonAnswer>> ReadAsync(LinkedPersonTurn turn,
        Func<CancellationToken, Task<bool>> channelAllowed, CancellationToken ct);
}
