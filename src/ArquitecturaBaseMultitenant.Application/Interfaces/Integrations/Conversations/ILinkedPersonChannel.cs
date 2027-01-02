using ArquitecturaBaseMultitenant.Application.Models.Conversations;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;

/// <summary>
/// Lo que el Asistente le pide al canal por el que preguntó una persona, sin conocerlo. El canal relee el chat, el vínculo, el
/// teléfono, el período y el permiso que tenía la pregunta. Sin el canal instalado no hay a quién contestar y el turno no corre.
/// </summary>
public interface ILinkedPersonChannel
{
    /// <summary>Corre como la persona dueña de la pregunta, en su organización.</summary>
    Task<bool> IsCurrentAsync(Guid userId, LinkedPersonOrigin origin, CancellationToken ct);

    /// <summary>Encola la entrega dentro de la transacción que cierra el turno, haya terminado bien o mal. No lleva contenido.</summary>
    Task AnswerReadyAsync(LinkedPersonTurn turn, CancellationToken ct);
}
