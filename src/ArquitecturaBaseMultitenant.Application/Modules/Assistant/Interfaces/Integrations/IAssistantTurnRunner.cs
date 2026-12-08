namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;

/// <summary>
/// Puerto de ejecución de un turno durable del Asistente por identificador (KAN-426, ADR 0076 §4).
/// </summary>
public interface IAssistantTurnRunner
{
    Task RunAsync(Guid turnId, CancellationToken cancellationToken);
}
