using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Services;

/// <summary>
/// Acredita la escritura de una pantalla dentro de la transacción que marca la propuesta. Retiene los bloqueos del destino
/// y de sus referencias hasta el commit. La fuente de lectura no toma bloqueos ni escribe.
/// </summary>
internal interface IAssistantActionWriteGuard
{
    string ActionKey { get; }

    Task<bool> CheckAsync(Guid targetId, uint? baseVersion, uint version, Guid ownerUserId, DateTime proposedAtUtc,
        IReadOnlyList<AssistantActionReference> references, CancellationToken ct);
}
