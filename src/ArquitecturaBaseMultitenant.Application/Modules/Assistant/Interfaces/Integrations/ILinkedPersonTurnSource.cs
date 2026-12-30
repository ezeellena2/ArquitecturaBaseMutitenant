using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Models.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;

/// <summary>Adaptación al motor de turnos. La lectura recupera el recibo guardado, nunca lo reconstruye a partir del pedido.</summary>
internal interface ILinkedPersonTurnSource
{
    // Releer vínculo, mensaje, método, período y consentimiento en el canal. Al admitir, repetir bajo bloqueo.
    Task<bool> IsCurrentAsync(ExecutionActor actor, LinkedPersonOrigin origin, CancellationToken ct);

    // El motor conserva admisión, cupo y recibo duradero por clave, ruta y contenido.
    Task<Result<LinkedPersonTurn>> AdmitAsync(ExecutionActor actor, LinkedPersonQuestion question,
        IdempotentRequest request, CancellationToken ct);

    Task<LinkedPersonReply?> FindAsync(ExecutionActor actor, Guid turnId, CancellationToken ct);
}

/// <summary>Lecturas completas del turno. Una lista vacía acredita que no hubo lecturas y null indica alcance desconocido.</summary>
internal sealed record LinkedPersonReply(LinkedPersonTurn Receipt, LinkedPersonAnswer Answer,
    IReadOnlyList<AssistantReadRequirement>? Reads)
{
    public override string ToString() => nameof(LinkedPersonReply);
}
