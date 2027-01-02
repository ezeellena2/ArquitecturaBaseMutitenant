using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.Request;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;

/// <summary>Admite la pregunta de una persona que llegó por un canal, en su conversación privada de ese día.</summary>
public interface IAssistantPersonTurnService
{
    /// <summary>Repetir el mismo mensaje devuelve el mismo turno. <paramref name="isCurrent"/> se vuelve a mirar antes de confirmar.</summary>
    Task<Result<LinkedPersonTurn>> AdmitAsync(ExecutionActor actor, LinkedPersonQuestion question,
        Func<CancellationToken, Task<bool>> isCurrent, CancellationToken ct);
}
