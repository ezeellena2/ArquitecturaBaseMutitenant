namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;

/// <summary>
/// El evento <c>queue</c> del stream (KAN-708): la consulta espera un lugar y tiene <paramref name="Ahead"/> antes; sale otra vez
/// con <paramref name="Waiting"/> en false cuando deja de esperar.
/// </summary>
public sealed record AssistantQueueEventResponse(Guid TurnId, bool Waiting, int Ahead);
